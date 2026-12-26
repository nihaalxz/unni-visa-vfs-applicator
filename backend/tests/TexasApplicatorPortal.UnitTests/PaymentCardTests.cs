using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using TexasApplicatorPortal.Api.Controllers;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Infrastructure.Persistence;
using TexasApplicatorPortal.Infrastructure.Services.Browser;
using TexasApplicatorPortal.Infrastructure.Services.Payments;

namespace TexasApplicatorPortal.UnitTests;

public sealed class PaymentCardTests
{
    private static ApplicatorDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<ApplicatorDbContext>()
            .UseInMemoryDatabase($"paycards-{Guid.NewGuid():N}")
            .Options;
        return new ApplicatorDbContext(opts);
    }

    private static PaymentCardService CreateService(ApplicatorDbContext db, string? explicitKey = "unit-test-card-secret-key-32-chars")
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "unit-test-jwt-signing-secret-key-value-123456"
            })
            .Build();

        return new PaymentCardService(
            db,
            Options.Create(new PaymentCardOptions { EncryptionKey = explicitKey }),
            config);
    }

    [Fact]
    public void Crypto_Roundtrip_UsesUniqueRandomNonces_AndMasksCorrectly()
    {
        var key = PaymentCardCrypto.ResolveKey(null, "jwt-secret-key-for-test-only");
        var digits = PaymentCardCrypto.NormalizeCardNumber("4111 1111 1111 4242");

        var (c1, n1, t1) = PaymentCardCrypto.EncryptPan(digits, key);
        var (c2, n2, t2) = PaymentCardCrypto.EncryptPan(digits, key);

        Assert.NotEqual(n1, n2);
        Assert.NotEqual(c1, c2);
        Assert.Equal("4111111111114242", PaymentCardCrypto.DecryptPan(c1, n1, t1, key));
        Assert.Equal("4111111111114242", PaymentCardCrypto.DecryptPan(c2, n2, t2, key));
        Assert.Equal("Visa", PaymentCardCrypto.DetectCardBrand(digits));
        Assert.Equal("**** **** **** 4242", PaymentCardCrypto.FormatMaskedNumber("4242", "Visa"));

        var (mm, yy) = PaymentCardCrypto.NormalizeExpiry("8", "2029");
        Assert.Equal("08", mm);
        Assert.Equal("29", yy);
    }

    [Fact]
    public async Task Service_EncryptsAtRest_MasksListings_EnforcesSingleDefault_AndPreservesPanOnMetadataUpdate()
    {
        using var db = CreateInMemoryDb();
        var service = CreateService(db);

        var card1 = await service.CreateCardAsync(1, "Admin", new UpsertPaymentCardRequest
        {
            Label = "Corporate Visa",
            CardholderName = "TEXAS TRAVELS WLL",
            CardNumber = "4111-1111-1111-4242",
            ExpiryMonth = "08",
            ExpiryYear = "29",
            IsDefault = true
        });

        Assert.Equal("**** **** **** 4242", card1.MaskedCardNumber);
        Assert.Equal("4242", card1.Last4);
        Assert.Equal("Visa", card1.CardBrand);
        Assert.True(card1.IsDefault);

        // Stored DB entity must hold encrypted bytes and NOT plaintext PAN.
        var dbEntity = await db.PaymentCards.SingleAsync(x => x.Id == card1.Id);
        Assert.NotEmpty(dbEntity.EncryptedCardNumber);
        Assert.NotEqual(System.Text.Encoding.UTF8.GetBytes("4111111111114242"), dbEntity.EncryptedCardNumber);

        // Update metadata without passing CardNumber -> existing encrypted PAN must stay intact.
        var updated1 = await service.UpdateCardAsync(card1.Id, "Admin", new UpsertPaymentCardRequest
        {
            Label = "Corporate Visa Updated",
            CardholderName = "TEXAS TRAVELS",
            CardNumber = null,
            ExpiryMonth = "09",
            ExpiryYear = "30",
            IsDefault = true
        });

        Assert.NotNull(updated1);
        Assert.Equal("Corporate Visa Updated", updated1!.Label);
        Assert.Equal("4242", updated1.Last4);
        Assert.Equal("09", updated1.ExpiryMonth);
        Assert.Equal("30", updated1.ExpiryYear);

        var decrypted1 = await service.GetCardForAutofillAsync(card1.Id);
        Assert.NotNull(decrypted1);
        Assert.Equal("4111111111114242", decrypted1!.CardNumber);
        Assert.Equal("TEXAS TRAVELS", decrypted1.CardholderName);

        // Creating a second default clears default on the first card.
        var card2 = await service.CreateCardAsync(1, "Admin", new UpsertPaymentCardRequest
        {
            Label = "Backup Mastercard",
            CardholderName = "TEXAS TRAVELS WLL",
            CardNumber = "5500000000001119",
            ExpiryMonth = "12",
            ExpiryYear = "2028",
            IsDefault = true
        });

        var list = await service.ListCardsAsync();
        Assert.Equal(2, list.Count);
        Assert.False(list.Single(x => x.Id == card1.Id).IsDefault);
        Assert.True(list.Single(x => x.Id == card2.Id).IsDefault);

        // Deactivating clears IsDefault and hides from active list.
        Assert.True(await service.DeactivateCardAsync(card2.Id));
        var activeOnly = await service.ListCardsAsync(includeInactive: false);
        Assert.Single(activeOnly);
        Assert.Equal(card1.Id, activeOnly[0].Id);
    }

    [Fact]
    public async Task Controller_EnforcesAdminOnlyWrites_AndOperatorReadOnlyAccess()
    {
        var controllerType = typeof(PaymentCardsController);
        var classAuth = controllerType.GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(classAuth);
        Assert.Equal("Admin,Operator", classAuth!.Roles);

        foreach (var writeMethod in new[] { "Create", "Update", "SetDefault", "Deactivate" })
        {
            var method = controllerType.GetMethod(writeMethod);
            Assert.NotNull(method);
            var auth = method!.GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(auth);
            Assert.Equal("Admin", auth!.Roles);
        }

        // Operator asking for includeInactive=true still only receives active cards.
        using var db = CreateInMemoryDb();
        var service = CreateService(db);
        var c1 = await service.CreateCardAsync(1, "Admin", new UpsertPaymentCardRequest
        {
            Label = "Active Card",
            CardholderName = "HOLDER",
            CardNumber = "4111111111114242",
            ExpiryMonth = "05",
            ExpiryYear = "29",
            IsDefault = true
        });
        var c2 = await service.CreateCardAsync(1, "Admin", new UpsertPaymentCardRequest
        {
            Label = "Inactive Card",
            CardholderName = "HOLDER",
            CardNumber = "4111111111119999",
            ExpiryMonth = "06",
            ExpiryYear = "29"
        });
        await service.DeactivateCardAsync(c2.Id);

        var controller = new PaymentCardsController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, "2"),
                        new Claim(ClaimTypes.Name, "Operator User"),
                        new Claim(ClaimTypes.Role, "Operator")
                    ], "TestAuth"))
                }
            }
        };

        var actionResult = await controller.List(includeInactive: true, CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(actionResult.Result);
        var items = Assert.IsAssignableFrom<IReadOnlyList<PaymentCardSummaryDto>>(ok.Value);
        Assert.Single(items);
        Assert.Equal(c1.Id, items[0].Id);
    }

    [Fact]
    public async Task PlaywrightAutofill_PopulatesHolderNumberAndExpiryAcrossIframe_WithoutTouchingCvvOrPay()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        var context = await browser.NewContextAsync();
        var page = await context.NewPageAsync();

        var html = @"<!doctype html>
<html>
<body>
  <form id=""credimax-form"">
    <div>
      <label for=""cardholder"">Cardholder name (exactly as shown on card) *</label>
      <input id=""cardholder"" name=""cardholderName"" type=""text"" />
    </div>
    <div>
      <label>Card number *</label>
      <iframe id=""hosted-card-frame"" srcdoc='<input id=""card-num"" placeholder=""Card number"" inputmode=""numeric"" autocomplete=""cc-number"" />'></iframe>
    </div>
    <div>
      <label>Expiry date *</label>
      <input id=""exp-mm"" placeholder=""MM /"" maxlength=""2"" />
      <input id=""exp-yy"" placeholder=""YY"" maxlength=""2"" />
    </div>
    <div>
      <label for=""sec-code"">Security code *</label>
      <input id=""sec-code"" name=""securityCode"" placeholder=""CVV"" autocomplete=""cc-csc"" />
    </div>
    <button id=""pay-btn"" type=""button"" onclick=""window.__payClicks = (window.__payClicks || 0) + 1;"">Pay BD20.000</button>
  </form>
</body>
</html>";

        await page.SetContentAsync(html, new PageSetContentOptions { WaitUntil = WaitUntilState.Load });
        var iframe = page.FrameLocator("#hosted-card-frame");
        await iframe.Locator("#card-num").WaitForAsync();

        var card = new DecryptedPaymentCardForAutofill(
            Id: 10,
            Label: "Corporate Visa",
            CardholderName: "TEXAS TRAVELS WLL",
            CardNumber: "4111111111114242",
            ExpiryMonth: "08",
            ExpiryYear: "29",
            MaskedCardNumber: "**** **** **** 4242");

        var result = await PaymentFormAutofillHelper.FillAsync(page, card, CancellationToken.None);

        Assert.Contains("CardholderName", result.FilledFields);
        Assert.Contains("CardNumber", result.FilledFields);
        Assert.Contains("ExpiryMonth", result.FilledFields);
        Assert.Contains("ExpiryYear", result.FilledFields);

        Assert.Equal("TEXAS TRAVELS WLL", await page.Locator("#cardholder").InputValueAsync());
        Assert.Equal("4111111111114242", await iframe.Locator("#card-num").InputValueAsync());
        Assert.Equal("08", await page.Locator("#exp-mm").InputValueAsync());
        Assert.Equal("29", await page.Locator("#exp-yy").InputValueAsync());

        // Security code MUST stay blank and Pay button MUST NOT be clicked.
        Assert.Equal(string.Empty, await page.Locator("#sec-code").InputValueAsync());
        var payClicks = await page.EvaluateAsync<int>("() => window.__payClicks || 0");
        Assert.Equal(0, payClicks);
    }
}
