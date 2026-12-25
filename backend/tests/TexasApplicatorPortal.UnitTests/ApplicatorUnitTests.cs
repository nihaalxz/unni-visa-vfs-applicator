using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TexasApplicatorPortal.Api.Controllers;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;
using TexasApplicatorPortal.Infrastructure.Persistence;
using TexasApplicatorPortal.Infrastructure.Services.Browser;
using TexasApplicatorPortal.Infrastructure.Services.Ocr;

namespace TexasApplicatorPortal.UnitTests;

public sealed class ApplicatorUnitTests
{
    private static ApplicatorDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<ApplicatorDbContext>()
            .UseInMemoryDatabase($"ApplicatorTest_{Guid.NewGuid():N}")
            .Options;
        return new ApplicatorDbContext(opts);
    }

    private static string BuildValidTd3Line2(string passport9, string nat3, string dob6, char sex, string exp6, string opt14)
    {
        var pCheck = IcaoPassportMrzParser.ComputeCheckDigit(passport9);
        var dCheck = IcaoPassportMrzParser.ComputeCheckDigit(dob6);
        var eCheck = IcaoPassportMrzParser.ComputeCheckDigit(exp6);
        var oCheck = IcaoPassportMrzParser.ComputeCheckDigit(opt14);

        var partial = $"{passport9}{pCheck}{nat3}{dob6}{dCheck}{sex}{exp6}{eCheck}{opt14}{oCheck}";
        var compositeInput = $"{passport9}{pCheck}{dob6}{dCheck}{exp6}{eCheck}{opt14}{oCheck}";
        var cCheck = IcaoPassportMrzParser.ComputeCheckDigit(compositeInput);
        return $"{partial}{cCheck}";
    }

    [Fact]
    public void MrzParser_ValidTd3Mrz_ParsesFieldsAndAllCheckDigitsPass()
    {
        var line1 = "P<INDRAZA<<MOHAMMAD<HASSAN<<<<<<<<<<<<<<<<<<";
        var line2 = BuildValidTd3Line2("AI948358<", "IND", "790101", 'M', "310515", "<<<<<<<<<<<<<<");

        var parsed = IcaoPassportMrzParser.TryParse(line1, line2);

        Assert.NotNull(parsed);
        Assert.True(parsed!.AllCheckDigitsValid);
        Assert.Equal("AI948358", parsed.PassportNumber);
        Assert.Equal("1979-01-01", parsed.DateOfBirth);
        Assert.Equal("2031-05-15", parsed.ExpiryDate);
        Assert.Equal("IND", parsed.NationalityCode);
        Assert.Equal("Indian", parsed.Nationality);
        Assert.Equal("Male", parsed.Gender);
        Assert.Equal("Mr.", parsed.Prefix);
        Assert.Equal("Raza", parsed.LastName);
        Assert.Equal("Mohammad Hassan", parsed.FirstName);
    }

    [Fact]
    public void MrzParser_TamperedCheckDigit_FlagsInvalid()
    {
        var line1 = "P<BHRAL<KHALIFA<<AHMED<<<<<<<<<<<<<<<<<<<<<<";
        var validLine2 = BuildValidTd3Line2("BHR123456", "BHR", "920412", 'M', "300801", "<<<<<<<<<<<<<<");
        var tamperedLine2 = validLine2[..9] + (validLine2[9] == '0' ? '9' : '0') + validLine2[10..];

        var parsed = IcaoPassportMrzParser.TryParse(line1, tamperedLine2);

        Assert.NotNull(parsed);
        Assert.False(parsed!.PassportCheckValid);
        Assert.False(parsed.AllCheckDigitsValid);
    }

    [Fact]
    public async Task DedicatedOcrService_NeverFallsBackToSharedGeminiApiKeyEnvVar()
    {
        await using var db = CreateInMemoryDb();
        var prevShared = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        var prevDedicated = Environment.GetEnvironmentVariable("APPLICATOR_OCR_GEMINI_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("GEMINI_API_KEY", "SHARED_PORTAL_KEY_MUST_BE_IGNORED");
            Environment.SetEnvironmentVariable("APPLICATOR_OCR_GEMINI_API_KEY", null);

            var svc = new DedicatedGeminiPassportOcrService(
                new DummyHttpClientFactory(),
                Options.Create(new DedicatedOcrOptions()),
                db,
                NullLogger<DedicatedGeminiPassportOcrService>.Instance);

            var status = await svc.GetStatusAsync();
            Assert.False(status.IsAvailable);
            Assert.False(status.HasSeparateApiKey);
            Assert.Null(svc.ResolveDedicatedApiKey());

            Environment.SetEnvironmentVariable("APPLICATOR_OCR_GEMINI_API_KEY", "AQ.EXPRESS_KEY_SAMPLE");
            var activeStatus = await svc.GetStatusAsync();
            Assert.True(activeStatus.IsAvailable);
            Assert.True(activeStatus.HasSeparateApiKey);
            Assert.Equal("AQ.EXPRESS_KEY_SAMPLE", svc.ResolveDedicatedApiKey());
            Assert.Equal(
                "https://aiplatform.googleapis.com/v1/publishers/google/models/gemini-3.5-flash-lite:generateContent",
                activeStatus.Endpoint);

            Assert.Equal(
                "https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:generateContent",
                svc.ResolveEndpointUrl("AIzaSySampleStudioKey", "gemini-3.5-flash-lite"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("GEMINI_API_KEY", prevShared);
            Environment.SetEnvironmentVariable("APPLICATOR_OCR_GEMINI_API_KEY", prevDedicated);
        }
    }

    [Fact]
    public void ReconcileAndValidate_PrefersValidMrzOverVisualTypos()
    {
        var line1 = "P<INDKUMAR<<RAVI<<<<<<<<<<<<<<<<<<<<<<<<<<<<";
        var line2 = BuildValidTd3Line2("Z1234567<", "IND", "900715", 'M', "321120", "<<<<<<<<<<<<<<");

        var raw = new DedicatedGeminiPassportOcrService.GeminiPassportPayload
        {
            FirstName = "Ravi",
            LastName = "Kumar",
            PassportNumber = "Z123456O", // OCR confused 7 with O visually
            DateOfBirth = "1990-07-15",
            IssueDate = "2022-11-21",
            ExpiryDate = "2032-11-20",
            NationalityCode = "IND",
            IssuingCountryCode = "IND",
            Gender = "Male",
            MrzLine1 = line1,
            MrzLine2 = line2
        };

        var result = DedicatedGeminiPassportOcrService.ReconcileAndValidate(raw, "dedicated-gemini:gemini-3.5-flash-lite");

        Assert.True(result.MrzVerified);
        Assert.Equal("Z1234567", result.PassportNumber);
        Assert.Equal("2022-11-21", result.IssueDate);
        Assert.Equal("High", result.Confidence);
        Assert.Contains(result.Warnings, w => w.Contains("adjusted from visual", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task DraftService_WorkflowAndOperatorIsolation_WorksCorrectly()
    {
        await using var db = CreateInMemoryDb();
        db.Users.AddRange(
            new ApplicatorUser { Id = 1, Name = "Op1", Email = "op1@test.local", PasswordHash = "x", Role = "Operator" },
            new ApplicatorUser { Id = 2, Name = "Op2", Email = "op2@test.local", PasswordHash = "x", Role = "Operator" },
            new ApplicatorUser { Id = 3, Name = "Admin", Email = "admin@test.local", PasswordHash = "x", Role = "Admin" }
        );
        await db.SaveChangesAsync();

        var service = new DraftService(db, new FakePassportOcrService());

        var created = await service.CreateDraftAsync(1, new CreateDraftRequest
        {
            TargetType = ApplicatorTargets.BahrainVisa,
            VisaCategory = "14 Days Tourist eVisa",
            CustomerEmail = "guest@example.com"
        });

        Assert.StartsWith("BHRAPP-", created.ReferenceCode);
        Assert.Equal(ApplicatorStages.DraftCreated, created.Stage);

        var checkDraft = await service.CreateDraftAsync(1, new CreateDraftRequest
        {
            TargetType = ApplicatorTargets.BahrainVisaCheck,
            VisaCategory = "Visa Status Check"
        });
        Assert.StartsWith("BHRCHK-", checkDraft.ReferenceCode);
        Assert.Equal(ApplicatorTargets.BahrainVisaCheck, checkDraft.TargetType);

        var vfsDraft = await service.CreateDraftAsync(1, new CreateDraftRequest
        {
            TargetType = ApplicatorTargets.SaudiVfs,
            VisaCategory = "Saudi Tourist / Business Visa"
        });
        Assert.StartsWith("VFSAPP-", vfsDraft.ReferenceCode);
        Assert.Equal(ApplicatorTargets.SaudiVfs, vfsDraft.TargetType);
        Assert.Equal(ApplicatorBrowserModes.LocalBrowser, vfsDraft.DefaultBrowserMode);
        Assert.Equal("https://connect.tasheer.com/appointment-services/booking-steps", vfsDraft.TargetPortalUrl);
        Assert.Equal(ApplicatorBrowserModes.EmbeddedBrowser, created.DefaultBrowserMode);
        Assert.Equal(ApplicatorBrowserModes.EmbeddedBrowser, checkDraft.DefaultBrowserMode);

        // Operator 2 cannot access Operator 1's draft; Admin can
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetDraftAsync(created.Id, 2, "Operator"));
        Assert.NotNull(await service.GetDraftAsync(created.Id, 3, "Admin"));

        // Upload passport image triggers OCR (unverified until human confirms)
        var fakeJpg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        var applicant = await service.UploadPassportAndExtractAsync(
            created.Id, 1, "Operator", fakeJpg, "passport.jpg", "image/jpeg");

        Assert.Equal("AI948358", applicant.PassportNumber);
        Assert.Equal("2021-05-16", applicant.IssueDate);
        Assert.True(applicant.MrzVerified);
        Assert.False(applicant.IsHumanVerified);

        // Human confirms details -> transitions draft stage to OcrVerified
        await service.UpdateApplicantAsync(created.Id, applicant.Id, 1, "Operator", new UpsertApplicantRequest
        {
            Prefix = "Mr.",
            FirstName = "Mohammad Hassan",
            LastName = "Raza",
            PassportNumber = "AI948358",
            DateOfBirth = "1979-01-01",
            IssueDate = "2021-05-16",
            ExpiryDate = "2031-05-15",
            NationalityCode = "IND",
            Nationality = "Indian",
            IssuingCountryCode = "IND",
            Gender = "Male",
            IsHumanVerified = true
        });

        var detail = await service.GetDraftAsync(created.Id, 1, "Operator");
        Assert.NotNull(detail);
        Assert.Equal(ApplicatorStages.OcrVerified, detail!.Stage);
        Assert.Single(detail.Applicants);
        Assert.True(await service.DeleteApplicantAsync(created.Id, applicant.Id, 1, "Operator"));
    }

    [Fact]
    public async Task BahrainAdapter_DoesNotFalseTriggerPayment_AndFillsJsfStyleRows()
    {
        using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();

        await page.SetContentAsync(@"
            <html><body><form>
              <table>
                <tr><td>Passport Number</td><td><input id='f:j_idt10' type='text' /></td></tr>
                <tr><td>Date of Birth</td><td>
                    <select id='f:dobD'><option value=''>Day</option><option value='07'>07</option></select>
                    <select id='f:dobM'><option value=''>Month</option><option value='04'>April</option></select>
                    <select id='f:dobY'><option value=''>Year</option><option value='1970'>1970</option></select>
                </td></tr>
                <tr><td>Sex</td><td>
                    <select id='f:sex'><option value=''>Select..</option><option value='M'>Male</option><option value='F'>Female</option></select>
                </td></tr>
                <tr><td>Passport Expiry Date</td><td>
                    <select id='f:expD'><option value=''>Day</option><option value='16'>16</option></select>
                    <select id='f:expM'><option value=''>Month</option><option value='05'>May</option></select>
                    <select id='f:expY'><option value=''>Year</option><option value='2028'>2028</option></select>
                </td></tr>
                <tr><td>Passport Issue Date</td><td>
                    <select id='f:issD'><option value=''>Day</option><option value='17'>17</option></select>
                    <select id='f:issM'><option value=''>Month</option><option value='05'>May</option></select>
                    <select id='f:issY'><option value=''>Year</option><option value='2018'>2018</option></select>
                </td></tr>
                <tr><td>Family Name</td><td><input id='f:j_idt20' type='text' /></td></tr>
                <tr><td>Given Names</td><td><input id='f:j_idt21' type='text' /></td></tr>
                <tr><td>Email Address</td><td><input id='f:j_idt22' type='text' /></td></tr>
              </table>
            </form></body></html>");

        var adapter = new TexasApplicatorPortal.Infrastructure.Services.Browser.BahrainVisaApplicatorAdapter(
            Options.Create(new BrowserSessionOptions()));

        Assert.False(await adapter.DetectPaymentScreenAsync(page));

        var draft = new ApplicatorDraft
        {
            TargetType = ApplicatorTargets.BahrainVisa,
            CustomerEmail = "test@gmail.com",
            Applicants =
            {
                new ApplicatorApplicant
                {
                    SortOrder = 1,
                    FirstName = "AKBER",
                    LastName = "MOHAMED",
                    PassportNumber = "S6617913",
                    DateOfBirth = new DateOnly(1970, 4, 7),
                    IssueDate = new DateOnly(2018, 5, 17),
                    ExpiryDate = new DateOnly(2028, 5, 16),
                    Nationality = "Indian",
                    Gender = "Male"
                }
            }
        };

        var outcome = await adapter.TryFillCurrentStepAsync(page, draft);

        Assert.Equal(ApplicatorStages.WaitingForHumanAction, outcome.NextStage);
        Assert.Equal("S6617913", await page.Locator("#f\\:j_idt10").InputValueAsync());
        Assert.Equal("MOHAMED", await page.Locator("#f\\:j_idt20").InputValueAsync());
        Assert.Equal("AKBER", await page.Locator("#f\\:j_idt21").InputValueAsync());
        Assert.Equal("test@gmail.com", await page.Locator("#f\\:j_idt22").InputValueAsync());
        Assert.Equal("M", await page.Locator("#f\\:sex").InputValueAsync());
        Assert.Equal("07", await page.Locator("#f\\:dobD").InputValueAsync());
        Assert.Equal("04", await page.Locator("#f\\:dobM").InputValueAsync());
        Assert.Equal("1970", await page.Locator("#f\\:dobY").InputValueAsync());
        Assert.Equal("16", await page.Locator("#f\\:expD").InputValueAsync());
        Assert.Equal("05", await page.Locator("#f\\:expM").InputValueAsync());
        Assert.Equal("2028", await page.Locator("#f\\:expY").InputValueAsync());
        Assert.Equal("17", await page.Locator("#f\\:issD").InputValueAsync());
        Assert.Equal("05", await page.Locator("#f\\:issM").InputValueAsync());
        Assert.Equal("2018", await page.Locator("#f\\:issY").InputValueAsync());
    }

    [Fact]
    public void BrowserTargetPolicy_ValidatesApprovedHttpsUrlsAndRejectsOpenRedirects()
    {
        var opts = new BrowserSessionOptions();

        Assert.Equal(
            "https://connect.tasheer.com/appointment-services/booking-steps",
            BrowserTargetPolicy.ResolveApprovedPortalUrl(opts, ApplicatorTargets.SaudiVfs));
        Assert.Equal(
            ApplicatorBrowserModes.LocalBrowser,
            BrowserTargetPolicy.ResolveDefaultBrowserMode(opts, ApplicatorTargets.SaudiVfs));
        Assert.Equal(
            ApplicatorBrowserModes.EmbeddedBrowser,
            BrowserTargetPolicy.ResolveDefaultBrowserMode(opts, ApplicatorTargets.BahrainVisa));

        Assert.Throws<InvalidOperationException>(() =>
            BrowserTargetPolicy.ValidateApprovedPortalUrl("http://connect.tasheer.com/appointment-services/booking-steps", ApplicatorTargets.SaudiVfs));
        Assert.Throws<InvalidOperationException>(() =>
            BrowserTargetPolicy.ValidateApprovedPortalUrl("https://evil.example.com/phish", ApplicatorTargets.SaudiVfs));
        Assert.Throws<InvalidOperationException>(() =>
            BrowserTargetPolicy.ValidateApprovedPortalUrl("https://user:pass@connect.tasheer.com/", ApplicatorTargets.SaudiVfs));
    }

    [Fact]
    public async Task ManualWorkflowActions_WorkWithoutPlaywright_AndPreventDuplicateCompletion()
    {
        var dbName = $"ApplicatorManualWorkflow_{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddDbContext<ApplicatorDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IApplicatorDbContext>(sp => sp.GetRequiredService<ApplicatorDbContext>());
        await using var sp = services.BuildServiceProvider();

        using (var seedScope = sp.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicatorDbContext>();
            db.Users.AddRange(
                new ApplicatorUser { Id = 10, Name = "Op1", Email = "op1@test.local", PasswordHash = "x", Role = "Operator" },
                new ApplicatorUser { Id = 20, Name = "Op2", Email = "op2@test.local", PasswordHash = "x", Role = "Operator" }
            );
            db.Drafts.Add(new ApplicatorDraft
            {
                Id = 100,
                ReferenceCode = "VFSAPP-10000001",
                TargetType = ApplicatorTargets.SaudiVfs,
                Stage = ApplicatorStages.DraftCreated,
                OperatorUserId = 10
            });
            await db.SaveChangesAsync();
        }

        var browserOptions = Options.Create(new BrowserSessionOptions());
        var adapters = new IGuidedTargetAdapter[]
        {
            new SaudiVfsApplicatorAdapter(browserOptions),
            new BahrainVisaApplicatorAdapter(browserOptions),
            new BahrainVisaCheckApplicatorAdapter(browserOptions)
        };

        await using var sessionService = new ApplicatorBrowserSessionService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            adapters,
            browserOptions,
            NullLogger<ApplicatorBrowserSessionService>.Instance);

        // Cross-operator access rejected
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            sessionService.ExecuteGuidedStepAsync(100, 20, "Operator", new BrowserStepActionRequest("PauseForHuman")));

        // Manual actions succeed without launching Playwright
        var paused = await sessionService.ExecuteGuidedStepAsync(100, 10, "Operator", new BrowserStepActionRequest("PauseForHuman"));
        Assert.Equal(ApplicatorStages.WaitingForHumanAction, paused.Stage);
        Assert.Equal("Stopped", paused.SessionStatus);
        Assert.False(sessionService.HasActiveSession(100));

        var review = await sessionService.ExecuteGuidedStepAsync(100, 10, "Operator", new BrowserStepActionRequest("MarkFinalReview"));
        Assert.Equal(ApplicatorStages.WaitingForFinalReview, review.Stage);

        var pay = await sessionService.ExecuteGuidedStepAsync(100, 10, "Operator", new BrowserStepActionRequest("MarkPayment"));
        Assert.Equal(ApplicatorStages.WaitingForPayment, pay.Stage);
        Assert.Contains("not independently verified", pay.PauseReason, StringComparison.OrdinalIgnoreCase);

        var completed = await sessionService.ExecuteGuidedStepAsync(
            100, 10, "Operator", new BrowserStepActionRequest("Complete", ExternalReferenceNo: "TASHEER-998877"));
        Assert.Equal(ApplicatorStages.Completed, completed.Stage);

        // Duplicate completion and post-completion transitions are blocked
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sessionService.ExecuteGuidedStepAsync(100, 10, "Operator", new BrowserStepActionRequest("Complete", ExternalReferenceNo: "TASHEER-000000")));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sessionService.ExecuteGuidedStepAsync(100, 10, "Operator", new BrowserStepActionRequest("Cancel")));

        using var verifyScope = sp.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicatorDbContext>();
        var saved = await verifyDb.Drafts.Include(d => d.StepLogs).FirstAsync(d => d.Id == 100);
        Assert.Equal("TASHEER-998877", saved.ExternalReferenceNo);
        Assert.NotNull(saved.CompletedAtUtc);
        Assert.Equal(4, saved.StepLogs.Count);
        Assert.All(saved.StepLogs, l => Assert.Equal(10, l.ActorUserId));
    }

    [Fact]
    public async Task PassportDownloadEndpoint_EnforcesAuthorizationContainmentAndAudit()
    {
        var dbName = $"ApplicatorDownload_{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddDbContext<ApplicatorDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IApplicatorDbContext>(sp => sp.GetRequiredService<ApplicatorDbContext>());
        await using var sp = services.BuildServiceProvider();

        var storageDir = Path.Combine(AppContext.BaseDirectory, "storage", "passports", "VFSAPP-DLTEST1");
        Directory.CreateDirectory(storageDir);
        var validFilePath = Path.Combine(storageDir, $"{Guid.NewGuid():N}.jpg");
        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46 };
        await File.WriteAllBytesAsync(validFilePath, jpegBytes);

        var outsideFilePath = Path.Combine(Path.GetTempPath(), $"outside_{Guid.NewGuid():N}.jpg");
        await File.WriteAllBytesAsync(outsideFilePath, jpegBytes);

        try
        {
            using (var seedScope = sp.CreateScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicatorDbContext>();
                db.Users.AddRange(
                    new ApplicatorUser { Id = 1, Name = "Op1", Email = "op1@test.local", PasswordHash = "x", Role = "Operator" },
                    new ApplicatorUser { Id = 2, Name = "Op2", Email = "op2@test.local", PasswordHash = "x", Role = "Operator" }
                );
                db.Drafts.AddRange(
                    new ApplicatorDraft { Id = 1, ReferenceCode = "VFSAPP-DLTEST1", TargetType = ApplicatorTargets.SaudiVfs, OperatorUserId = 1 },
                    new ApplicatorDraft { Id = 2, ReferenceCode = "VFSAPP-DLTEST2", TargetType = ApplicatorTargets.SaudiVfs, OperatorUserId = 1 }
                );
                db.Applicants.AddRange(
                    new ApplicatorApplicant
                    {
                        Id = 11,
                        DraftId = 1,
                        SortOrder = 1,
                        FirstName = "Test",
                        LastName = "User",
                        PassportFileName = "../../secret passport.jpg",
                        PassportFilePath = validFilePath
                    },
                    new ApplicatorApplicant
                    {
                        Id = 12,
                        DraftId = 2,
                        SortOrder = 1,
                        FirstName = "Traversal",
                        LastName = "Test",
                        PassportFileName = "outside.jpg",
                        PassportFilePath = outsideFilePath
                    }
                );
                await db.SaveChangesAsync();
            }

            using var scope = sp.CreateScope();
            var dbCtx = scope.ServiceProvider.GetRequiredService<ApplicatorDbContext>();
            var draftService = new DraftService(dbCtx, new FakePassportOcrService());
            var browserOptions = Options.Create(new BrowserSessionOptions());
            await using var browserService = new ApplicatorBrowserSessionService(
                sp.GetRequiredService<IServiceScopeFactory>(),
                Array.Empty<IGuidedTargetAdapter>(),
                browserOptions,
                NullLogger<ApplicatorBrowserSessionService>.Instance);

            DraftsController CreateController(long uid, string role)
            {
                var ctrl = new DraftsController(draftService, browserService, browserOptions);
                ctrl.ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                        {
                            new Claim(ClaimTypes.NameIdentifier, uid.ToString()),
                            new Claim(ClaimTypes.Role, role)
                        }, "TestAuth"))
                    }
                };
                return ctrl;
            }

            // Cross-operator access rejected (403 Forbid)
            var forbidden = await CreateController(2, "Operator").DownloadPassport(1, 11, CancellationToken.None);
            Assert.IsType<ForbidResult>(forbidden);

            // Applicant/draft mismatch rejected (404 NotFound)
            var mismatch = await CreateController(1, "Operator").DownloadPassport(2, 11, CancellationToken.None);
            Assert.IsType<NotFoundObjectResult>(mismatch);

            // Path outside storage/passports rejected (403 Forbid)
            var traversal = await CreateController(1, "Operator").DownloadPassport(2, 12, CancellationToken.None);
            Assert.IsType<ForbidResult>(traversal);

            // Authorized download succeeds with safe filename, JPEG MIME, Cache-Control: no-store, and audit log
            var okCtrl = CreateController(1, "Operator");
            var okResult = await okCtrl.DownloadPassport(1, 11, CancellationToken.None);
            var fileResult = Assert.IsType<FileContentResult>(okResult);
            Assert.Equal("image/jpeg", fileResult.ContentType);
            Assert.Equal(jpegBytes, fileResult.FileContents);
            Assert.DoesNotContain("..", fileResult.FileDownloadName);
            Assert.DoesNotContain("/", fileResult.FileDownloadName);
            Assert.Contains("no-store", okCtrl.Response.Headers.CacheControl.ToString(), StringComparison.OrdinalIgnoreCase);

            var auditLogs = await dbCtx.StepLogs.Where(l => l.DraftId == 1).ToListAsync();
            Assert.Contains(auditLogs, l => l.Message.Contains("Downloaded original passport file", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            try { if (Directory.Exists(storageDir)) Directory.Delete(storageDir, true); } catch { }
            try { if (File.Exists(outsideFilePath)) File.Delete(outsideFilePath); } catch { }
        }
    }

    [Fact]
    public async Task PresetService_CrudDuplicateDefaultAndSnapshotIsolation_Works()
    {
        await using var db = CreateInMemoryDb();
        db.Users.AddRange(
            new ApplicatorUser { Id = 1, Name = "Admin", Email = "admin@test.local", PasswordHash = "x", Role = "Admin" },
            new ApplicatorUser { Id = 2, Name = "Op1", Email = "op1@test.local", PasswordHash = "x", Role = "Operator" }
        );
        await db.SaveChangesAsync();

        var presetService = new PresetService(db);
        var draftService = new DraftService(db, new FakePassportOcrService());

        var p1 = await presetService.CreatePresetAsync(1, "Admin", new UpsertPresetRequest
        {
            Name = "Bahrain - Tourism - Individual",
            TargetType = ApplicatorTargets.SaudiVfs,
            ApplicationCountryCode = "Bahrain",
            VisaType = "Tourism",
            EntryCount = "Single",
            VisaValidity = "90 Days",
            ApplicationFor = "Individual",
            VfsCenter = "Manama - Dana Mall",
            SaudiMission = "Saudi Mission in Manama",
            IsDefault = true
        });

        var dup = await presetService.DuplicatePresetAsync(p1.Id, 2, "Op1");
        Assert.NotNull(dup);
        Assert.False(dup!.IsDefault);
        Assert.Contains("(Copy)", dup.Name);

        // Make second preset default -> clears IsDefault from first
        var p2 = await presetService.CreatePresetAsync(1, "Admin", new UpsertPresetRequest
        {
            Name = "Bahrain - Business - Multiple",
            TargetType = ApplicatorTargets.SaudiVfs,
            ApplicationCountryCode = "Bahrain",
            VisaType = "Business Visit",
            EntryCount = "Multiple",
            VisaValidity = "180 Days",
            ApplicationFor = "Individual",
            VfsCenter = "Manama - Dana Mall",
            SaudiMission = "Saudi Mission in Manama",
            PortOfEntry = "King Fahd Causeway",
            PurposeOfVisit = "Business meetings",
            TransportMode = "Land",
            IsDefault = true
        });

        var reloadedP1 = await presetService.GetPresetAsync(p1.Id);
        Assert.False(reloadedP1!.IsDefault);

        // Create draft & apply preset snapshot
        var draft = await draftService.CreateDraftAsync(2, new CreateDraftRequest
        {
            TargetType = ApplicatorTargets.SaudiVfs,
            VisaCategory = "Initial"
        });
        var applied = await draftService.ApplyPresetAsync(draft.Id, p2.Id, 2, "Operator");
        Assert.Equal("Business Visit", applied!.VisaType);
        Assert.Equal("King Fahd Causeway", applied.PortOfEntry);

        // Modifying or deactivating preset later does NOT silently mutate applied draft
        await presetService.UpdatePresetAsync(p2.Id, new UpsertPresetRequest
        {
            Name = p2.Name,
            TargetType = ApplicatorTargets.SaudiVfs,
            ApplicationCountryCode = "UAE",
            VisaType = "Family Visit",
            EntryCount = "Single",
            VisaValidity = "30 Days",
            ApplicationFor = "Family",
            VfsCenter = "Dubai Center",
            SaudiMission = "Riyadh",
            PortOfEntry = "King Khalid Airport",
            PurposeOfVisit = "Visit",
            TransportMode = "Air",
            IsDefault = true
        });
        await presetService.DeactivatePresetAsync(p2.Id);

        var draftAfterPresetChange = await draftService.GetDraftAsync(draft.Id, 2, "Operator");
        Assert.Equal("Bahrain", draftAfterPresetChange!.ApplicationCountryCode);
        Assert.Equal("Business Visit", draftAfterPresetChange.VisaType);
        Assert.Equal("King Fahd Causeway", draftAfterPresetChange.PortOfEntry);
    }

    [Fact]
    public void ReconcileAndValidate_ExtractsExtendedOcrFieldsWithoutInventingRestrictedData()
    {
        var line1 = "P<INDRAZA<<MOHAMMAD<HASSAN<<ALI<<<<<<<<<<<<<<";
        var line2 = BuildValidTd3Line2("AI948358<", "IND", "790101", 'M', "310515", "<<<<<<<<<<<<<<");

        var raw = new DedicatedGeminiPassportOcrService.GeminiPassportPayload
        {
            FirstName = "Mohammad",
            LastName = "Raza",
            AdditionalGivenNames = "Hassan Ali",
            PassportNumber = "AI948358",
            DateOfBirth = "1979-01-01",
            IssueDate = "2021-05-16",
            ExpiryDate = "2031-05-15",
            PlaceOfBirth = "MUMBAI",
            PlaceOfIssue = "MANAMA",
            PassportType = "Normal",
            NationalityCode = "IND",
            IssuingCountryCode = "IND",
            Gender = "Male",
            MrzLine1 = line1,
            MrzLine2 = line2
        };

        var result = DedicatedGeminiPassportOcrService.ReconcileAndValidate(raw, "dedicated-gemini:gemini-3.5-flash-lite");

        Assert.True(result.MrzVerified);
        Assert.Equal("MUMBAI", result.PlaceOfBirth);
        Assert.Equal("MANAMA", result.PlaceOfIssue);
        Assert.Equal("Normal", result.PassportType);
        Assert.Equal("Hassan Ali", result.AdditionalGivenNames);
        Assert.NotNull(result.FieldProvenance);
        Assert.Equal("MRZ", result.FieldProvenance!["passportNumber"]);
        Assert.Equal("Visual OCR", result.FieldProvenance["placeOfBirth"]);
        Assert.Equal("Visual OCR", result.FieldProvenance["placeOfIssue"]);

        // Non-ISO DD/MM/YYYY and DD MMM YYYY passport date formats + shorthand Gender
        var rawNonIso = new DedicatedGeminiPassportOcrService.GeminiPassportPayload
        {
            FirstName = "RAHILA",
            LastName = "ANJUM",
            PassportNumber = "Y1233564",
            DateOfBirth = "06/05/1995",
            IssueDate = "06 MAY 2024",
            ExpiryDate = "05/05/2034",
            Gender = "F"
        };
        var nonIsoResult = DedicatedGeminiPassportOcrService.ReconcileAndValidate(rawNonIso, "dedicated-gemini:test");
        Assert.Equal("1995-05-06", nonIsoResult.DateOfBirth);
        Assert.Equal("2024-05-06", nonIsoResult.IssueDate);
        Assert.Equal("2034-05-05", nonIsoResult.ExpiryDate);
        Assert.Equal("Female", nonIsoResult.Gender);
    }

    [Fact]
    public async Task DraftService_IdentityEditResetsHumanVerification_AndSecondPageMergesSafely()
    {
        await using var db = CreateInMemoryDb();
        db.Users.Add(new ApplicatorUser { Id = 1, Name = "Op1", Email = "op1@test.local", PasswordHash = "x", Role = "Operator" });
        await db.SaveChangesAsync();

        var service = new DraftService(db, new FakePassportOcrService());
        var draft = await service.CreateDraftAsync(1, new CreateDraftRequest
        {
            TargetType = ApplicatorTargets.SaudiVfs,
            VisaCategory = "Tourism"
        });

        var fakeJpg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        var applicant = await service.UploadPassportAndExtractAsync(draft.Id, 1, "Operator", fakeJpg, "p1.jpg", "image/jpeg");

        // Verify applicant
        var verified = await service.UpdateApplicantAsync(draft.Id, applicant.Id, 1, "Operator", new UpsertApplicantRequest
        {
            Prefix = "Mr.",
            FirstName = "Mohammad Hassan",
            LastName = "Raza",
            PassportNumber = "AI948358",
            DateOfBirth = "1979-01-01",
            IssueDate = "2021-05-16",
            ExpiryDate = "2031-05-15",
            NationalityCode = "IND",
            Nationality = "Indian",
            IssuingCountryCode = "IND",
            Gender = "Male",
            Religion = "Islam",
            HasArabicPassport = false,
            IsHumanVerified = true
        });
        Assert.True(verified!.IsHumanVerified);
        Assert.Equal(false, verified.HasArabicPassport);

        // Editing an identity field without explicitly setting IsHumanVerified=true triggers re-verification
        var edited = await service.UpdateApplicantAsync(draft.Id, applicant.Id, 1, "Operator", new UpsertApplicantRequest
        {
            Prefix = "Mr.",
            FirstName = "Mohammad Hassan Edited",
            LastName = "Raza",
            PassportNumber = "AI948358",
            DateOfBirth = "1979-01-01",
            IssueDate = "2021-05-16",
            ExpiryDate = "2031-05-15",
            NationalityCode = "IND",
            Nationality = "Indian",
            IssuingCountryCode = "IND",
            Gender = "Male",
            IsHumanVerified = true
        });
        Assert.False(edited!.IsHumanVerified);

        // Additional passport page populates missing visual fields while preserving primary MRZ PassportNumber
        var merged = await service.UploadAdditionalPassportPageAsync(
            draft.Id, applicant.Id, 1, "Operator", fakeJpg, "p2.jpg", "image/jpeg");
        Assert.NotNull(merged);
        Assert.Equal("AI948358", merged!.PassportNumber);
        Assert.Equal("MUMBAI", merged.PlaceOfBirth);
        Assert.Equal("MANAMA", merged.PlaceOfIssue);
    }

    [Fact]
    public async Task ExtensionAuthService_EnforcesPairingApprovalExpiryReplayIsolationAndVerification()
    {
        await using var db = CreateInMemoryDb();
        db.Users.AddRange(
            new ApplicatorUser { Id = 1, Name = "Op1", Email = "op1@test.local", PasswordHash = "x", Role = "Operator" },
            new ApplicatorUser { Id = 2, Name = "Op2", Email = "op2@test.local", PasswordHash = "x", Role = "Operator" }
        );
        var draft1 = new ApplicatorDraft
        {
            Id = 501,
            ReferenceCode = "VFSAPP-EXT01",
            TargetType = ApplicatorTargets.SaudiVfs,
            Stage = ApplicatorStages.OcrVerified,
            OperatorUserId = 1,
            ApplicationCountryCode = "Bahrain",
            VisaType = "Tourism",
            InvitationNumber = "00451290",
            SponsorIdentificationNumber = "00123456"
        };
        var draft2 = new ApplicatorDraft
        {
            Id = 502,
            ReferenceCode = "VFSAPP-EXT02",
            TargetType = ApplicatorTargets.SaudiVfs,
            Stage = ApplicatorStages.DraftCreated,
            OperatorUserId = 2
        };
        db.Drafts.AddRange(draft1, draft2);
        db.Applicants.AddRange(
            new ApplicatorApplicant
            {
                Id = 701,
                DraftId = 501,
                SortOrder = 0,
                FirstName = "AHMED",
                LastName = "KHAN",
                PassportNumber = "N9988776",
                NationalityCode = "IND",
                Nationality = "Indian",
                DateOfBirth = new DateOnly(1990, 5, 12),
                IsHumanVerified = true,
                MrzVerified = true,
                PassportFilePath = "secret/physical/path/passport.jpg"
            },
            new ApplicatorApplicant
            {
                Id = 702,
                DraftId = 501,
                SortOrder = 1,
                FirstName = "UNVERIFIED",
                LastName = "USER",
                PassportNumber = "U1122334",
                IsHumanVerified = false
            },
            new ApplicatorApplicant
            {
                Id = 703,
                DraftId = 502,
                SortOrder = 0,
                FirstName = "OTHER",
                LastName = "DRAFT",
                PassportNumber = "O5556667",
                IsHumanVerified = true
            }
        );
        await db.SaveChangesAsync();

        var extOpts = Options.Create(new ExtensionOptions
        {
            PairingExpiryMinutes = 5,
            SessionExpiryHours = 4,
            MaxRequestsPerMinute = 5
        });
        var service = new ExtensionAuthService(db, Options.Create(new BrowserSessionOptions()), extOpts);

        // 1. Cross-user pairing creation rejected
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.CreatePairingAsync(501, 2, "Operator", null));

        // 2. Pending pairing cannot be exchanged before approval
        var pairing = await service.CreatePairingAsync(501, 1, "Operator", "ext-abc");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ExchangePairingAsync(new ExchangeExtensionPairingRequest { PairingCode = pairing.PairingCode, ExtensionId = "ext-abc", DeviceLabel = "Chrome" }, "k1"));

        // 3. Approve and exchange succeeds once
        var approved = await service.ApprovePairingAsync(pairing.PairingId, 1, "Operator", "ext-abc");
        Assert.Equal(ExtensionPairingStatuses.Approved, approved!.Status);

        var session = await service.ExchangePairingAsync(
            new ExchangeExtensionPairingRequest { PairingCode = pairing.PairingCode, ExtensionId = "ext-abc", DeviceLabel = "Brave Windows" }, "k1");
        Assert.StartsWith("txext_", session.ExtensionSessionToken);
        Assert.Equal("00451290", (await service.GetExtensionDraftAsync(session.ExtensionSessionToken, "ext-abc"))!.InvitationNumber);

        // 4. Replay of single-use pairing code rejected
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.ExchangePairingAsync(new ExchangeExtensionPairingRequest { PairingCode = pairing.PairingCode, ExtensionId = "ext-abc", DeviceLabel = "Chrome" }, "k2"));

        // 5. Expired pairing rejected
        var expiredPairing = new ApplicatorExtensionPairing
        {
            PairingCodeHash = new string('A', 64),
            DraftId = 501,
            OperatorUserId = 1,
            Status = ExtensionPairingStatuses.Approved,
            CreatedAtUtc = DateTime.UtcNow.AddMinutes(-20),
            ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1)
        };
        db.ExtensionPairings.Add(expiredPairing);
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ApprovePairingAsync(expiredPairing.Id, 1, "Operator", null));

        // 6. Unverified applicant and cross-draft applicant rejected; verified list excludes unverified
        var verifiedList = await service.ListVerifiedApplicantsAsync(session.ExtensionSessionToken, "ext-abc");
        Assert.Single(verifiedList);
        Assert.Equal(701, verifiedList[0].Id);
        Assert.DoesNotContain("N9988776", verifiedList[0].MaskedPassportNumber);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.GetVerifiedApplicantAsync(session.ExtensionSessionToken, "ext-abc", 702, "personal"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.GetVerifiedApplicantAsync(session.ExtensionSessionToken, "ext-abc", 703, "personal"));

        // 7. Section scoping excludes passportNumber when section=personal
        var personalOnly = await service.GetVerifiedApplicantAsync(session.ExtensionSessionToken, "ext-abc", 701, "personal");
        Assert.Equal("AHMED", personalOnly.FirstName);
        Assert.Null(personalOnly.PassportNumber);
        Assert.Equal("1990-05-12", personalOnly.DateOfBirth);

        // 8. Activity logging records counts without personal values
        await service.RecordActivityAsync(session.ExtensionSessionToken, "ext-abc", new ExtensionActivityRequest
        {
            EventType = "FieldFill",
            StepName = "Applicants Details",
            ApplicantId = 701,
            FilledCount = 6,
            SkippedCount = 1,
            ConflictCount = 0
        });
        var activityLog = await db.StepLogs.OrderByDescending(l => l.Id).FirstAsync(l => l.DraftId == 501);
        Assert.DoesNotContain("N9988776", activityLog.Message);
        Assert.DoesNotContain("AHMED", activityLog.Message);

        // 9. Revocation blocks further session access
        Assert.True(await service.RevokeByTokenAsync(session.ExtensionSessionToken, "ext-abc"));
        Assert.Null(await service.ValidateSessionTokenAsync(session.ExtensionSessionToken, "ext-abc"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.GetVerifiedApplicantAsync(session.ExtensionSessionToken, "ext-abc", 701, "all"));

        // 10. Rate limit rejects excess requests per minute
        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                service.ExchangePairingAsync(new ExchangeExtensionPairingRequest { PairingCode = "BADCODE99" }, "rate-ip"));
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ExchangePairingAsync(new ExchangeExtensionPairingRequest { PairingCode = "BADCODE99" }, "rate-ip"));
    }

    private sealed class DummyHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    [Fact]
    public void BrowserTargetPolicy_IncludesBahrainVisaPayPrintWithEmbeddedDefault()
    {
        var opts = new BrowserSessionOptions();
        var url = BrowserTargetPolicy.ResolveApprovedPortalUrl(opts, ApplicatorTargets.BahrainVisaPayPrint);
        var mode = BrowserTargetPolicy.ResolveDefaultBrowserMode(opts, ApplicatorTargets.BahrainVisaPayPrint);

        Assert.Equal("https://www.evisa.gov.bh/VISA/visaInput?nav=P01&P01=r", url);
        Assert.Equal(ApplicatorBrowserModes.EmbeddedBrowser, mode);

        var natCands = BahrainVisaPayPrintApplicatorAdapter.BuildNationalityCandidates("Indian", "IND");
        Assert.Contains("IND", natCands);
        Assert.Contains("India", natCands);
    }

    [Fact]
    public async Task BahrainVisaPayPrintAdapter_FillsPassportNationalityDobAndAppRef_LeavingCaptchaForHuman()
    {
        using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var page = await browser.NewPageAsync();

        await page.SetContentAsync(@"
            <html><body><form name='inputForm' id='inputForm'>
              <input name='passportNumber' type='text' value='' />
              <select name='nationality' size='1'>
                <option value=''>Select...</option>
                <option value='IND'>India</option>
                <option value='PAK'>Pakistan</option>
              </select>
              <select name='dayOfBirth' size='1'>
                <option value=''>Day</option>
                <option value='20'>20</option>
              </select>
              <select name='monthOfBirth' size='1'>
                <option value=''>Month</option>
                <option value='MAY'>MAY</option>
              </select>
              <select name='yearOfBirth' size='1'>
                <option value='Year'>Year</option>
                <option value='1985'>1985</option>
              </select>
              <input name='applicationNo' type='text' value='' />
              <img id='captcha_image' src='/VISA/captchaGenerator' alt='captcha image' />
              <input id='captchaInput' name='captchaInput' type='text' value='' />
            </form></body></html>");

        var adapter = new TexasApplicatorPortal.Infrastructure.Services.Browser.BahrainVisaPayPrintApplicatorAdapter(
            Options.Create(new BrowserSessionOptions()));

        var draft = new ApplicatorDraft
        {
            TargetType = ApplicatorTargets.BahrainVisaPayPrint,
            ExternalReferenceNo = "9591731",
            Applicants =
            {
                new ApplicatorApplicant
                {
                    SortOrder = 1,
                    FirstName = "Hardik Indravadanji",
                    LastName = "Pandya",
                    PassportNumber = "C9372374",
                    DateOfBirth = new DateOnly(1985, 5, 20),
                    Nationality = "Indian"
                }
            }
        };

        var outcome = await adapter.TryFillCurrentStepAsync(page, draft);

        Assert.Equal(ApplicatorStages.WaitingForHumanAction, outcome.NextStage);
        Assert.Contains("Prefilled 6 field(s)", outcome.PauseReason);
        Assert.Equal("C9372374", await page.Locator("input[name='passportNumber']").InputValueAsync());
        Assert.Equal("IND", await page.Locator("select[name='nationality']").InputValueAsync());
        Assert.Equal("20", await page.Locator("select[name='dayOfBirth']").InputValueAsync());
        Assert.Equal("MAY", await page.Locator("select[name='monthOfBirth']").InputValueAsync());
        Assert.Equal("1985", await page.Locator("select[name='yearOfBirth']").InputValueAsync());
        Assert.Equal("9591731", await page.Locator("input[name='applicationNo']").InputValueAsync());
        Assert.Equal(string.Empty, await page.Locator("input[name='captchaInput']").InputValueAsync());
    }

    [Fact]
    public async Task PrintPendingService_ListsEnrichesAndPreparesIdempotentDraft()
    {
        await using var db = CreateInMemoryDb();
        db.Users.Add(new ApplicatorUser
        {
            Id = 1,
            Name = "Operator One",
            Email = "op1@texasapplicator.local",
            PasswordHash = "x",
            Role = "Operator"
        });
        await db.SaveChangesAsync();

        var draftService = new DraftService(db, new FakePassportOcrService());
        var fakeSalesClient = new FakeSalesPrintQueueClient();
        var svc = new PrintPendingService(db, fakeSalesClient, draftService);

        var list = await svc.ListPrintPendingAsync(1, "Operator");
        Assert.True(list.SalesPortalConfigured);
        Assert.True(list.SalesPortalReachable);
        var row = Assert.Single(list.Items);
        Assert.Equal("TXSVISA-501", row.DocumentNumber);
        Assert.Null(row.ExistingDraftId);

        // First prepare creates draft + pre-verified applicant
        var prepared = await svc.PrepareDraftForPrintAsync(501, 5011, 1, "Operator");
        Assert.Equal(ApplicatorTargets.BahrainVisaPayPrint, prepared.TargetType);
        Assert.Equal("9583466", prepared.ExternalReferenceNo);
        Assert.Equal(501, prepared.SourceSalesVisaId);
        Assert.Equal(5011, prepared.SourceSalesApplicantId);
        var app = Assert.Single(prepared.Applicants);
        Assert.Equal("Y6200640", app.PassportNumber);
        Assert.Equal("Indian", app.Nationality);
        Assert.Equal("1988-07-14", app.DateOfBirth);
        Assert.True(app.IsHumanVerified);

        // List now enriches with ExistingDraftId
        var listAfter = await svc.ListPrintPendingAsync(1, "Operator");
        Assert.Equal(1, listAfter.PreparedDraftCount);
        Assert.Equal(prepared.Id, listAfter.Items[0].ExistingDraftId);

        // Second prepare reuses same draft idempotently
        var preparedAgain = await svc.PrepareDraftForPrintAsync(501, 5011, 1, "Operator");
        Assert.Equal(prepared.Id, preparedAgain.Id);

        // Rejects non-Approved visa cleanly
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.PrepareDraftForPrintAsync(502, null, 1, "Operator"));
    }

    private sealed class FakeSalesPrintQueueClient : ISalesVisaPrintQueueClient
    {
        public bool IsConfigured => true;

        public Task<SalesPrintPendingFetchResult> GetApprovedBahrainApplicantsAsync(
            string? search = null,
            int page = 1,
            int pageSize = 200,
            CancellationToken ct = default)
        {
            IReadOnlyList<PrintPendingVisaItemDto> items =
            [
                new PrintPendingVisaItemDto(
                    VisaApplicationId: 501,
                    ApplicantId: 5011,
                    DocumentNumber: "TXSVISA-501",
                    HeadName: "Ali Head",
                    ClientType: "customer",
                    SalesmanName: "Sam Sales",
                    VisaPackName: "Bahrain 2 Weeks",
                    ProcessingStatus: "Approved",
                    PaymentStatus: "Paid",
                    Prefix: "Mr",
                    FirstName: "Kashim",
                    LastName: "Ansari",
                    ApplicantFullName: "Mr Kashim Ansari",
                    Gender: "Male",
                    PassportNo: "Y6200640",
                    Nationality: "Indian",
                    DateOfBirth: "1988-07-14",
                    GovtFeeReference: "9583466",
                    CreatedAtUtc: DateTime.UtcNow)
            ];
            return Task.FromResult(new SalesPrintPendingFetchResult(true, true, items));
        }

        public Task<SalesVisaApplicationDetailForPrintDto?> GetVisaApplicationDetailAsync(
            long visaApplicationId,
            CancellationToken ct = default)
        {
            if (visaApplicationId == 501)
            {
                return Task.FromResult<SalesVisaApplicationDetailForPrintDto?>(new SalesVisaApplicationDetailForPrintDto(
                    Id: 501,
                    DocumentNumber: "TXSVISA-501",
                    VisaPackName: "Bahrain 2 Weeks",
                    ClientType: "customer",
                    HeadName: "Ali Head",
                    ProcessingStatus: "Approved",
                    PaymentStatus: "Paid",
                    Applicants:
                    [
                        new SalesVisaApplicantForPrintDto(
                            5011,
                            "Mr",
                            "Kashim",
                            "Ansari",
                            new DateTime(1988, 7, 14),
                            "Indian",
                            "+97333000000",
                            "kashim@example.com",
                            "Y6200640",
                            "9583466")
                    ]));
            }

            if (visaApplicationId == 502)
            {
                return Task.FromResult<SalesVisaApplicationDetailForPrintDto?>(new SalesVisaApplicationDetailForPrintDto(
                    Id: 502,
                    DocumentNumber: "TXSVISA-502",
                    VisaPackName: "Bahrain 2 Weeks",
                    ClientType: "customer",
                    HeadName: "Ali Head",
                    ProcessingStatus: "Govt Portal Processing",
                    PaymentStatus: "Paid",
                    Applicants: Array.Empty<SalesVisaApplicantForPrintDto>()));
            }

            return Task.FromResult<SalesVisaApplicationDetailForPrintDto?>(null);
        }
    }

    private sealed class FakePassportOcrService : IDedicatedPassportOcrService
    {
        public Task<PassportOcrStatusDto> GetStatusAsync(CancellationToken ct = default)
            => Task.FromResult(new PassportOcrStatusDto(true, "fake", "local", true, 0, 500));

        public Task<PassportOcrResultDto> ExtractAndRecordAsync(
            long userId,
            long? draftId,
            byte[] fileBytes,
            string fileName,
            string? contentType,
            CancellationToken ct = default)
        {
            var isSecondPage = fileName.Contains("p2", StringComparison.OrdinalIgnoreCase);
            return Task.FromResult(new PassportOcrResultDto(
                Prefix: isSecondPage ? string.Empty : "Mr.",
                FirstName: isSecondPage ? string.Empty : "Mohammad Hassan",
                LastName: isSecondPage ? string.Empty : "Raza",
                FullName: isSecondPage ? string.Empty : "Mohammad Hassan Raza",
                PassportNumber: "AI948358",
                DateOfBirth: isSecondPage ? string.Empty : "1979-01-01",
                IssueDate: isSecondPage ? string.Empty : "2021-05-16",
                ExpiryDate: isSecondPage ? string.Empty : "2031-05-15",
                NationalityCode: isSecondPage ? string.Empty : "IND",
                Nationality: isSecondPage ? string.Empty : "Indian",
                IssuingCountryCode: isSecondPage ? string.Empty : "IND",
                Gender: isSecondPage ? string.Empty : "Male",
                MrzLine1: isSecondPage ? string.Empty : "P<INDRAZA<<MOHAMMAD<HASSAN<<<<<<<<<<<<<<<<<<",
                MrzLine2: isSecondPage ? string.Empty : "AI948358<0IND7901015M3105152<<<<<<<<<<<<<<08",
                MrzVerified: !isSecondPage,
                PassportCheckValid: !isSecondPage,
                DobCheckValid: !isSecondPage,
                ExpiryCheckValid: !isSecondPage,
                CompositeCheckValid: !isSecondPage,
                Confidence: "High",
                IsExpired: false,
                ExpiresWithinSixMonths: false,
                Warnings: Array.Empty<string>(),
                EngineUsed: "fake",
                PlaceOfBirth: isSecondPage ? "MUMBAI" : null,
                PlaceOfIssue: isSecondPage ? "MANAMA" : null,
                PassportType: isSecondPage ? "Normal" : null,
                AdditionalGivenNames: null,
                FieldProvenance: new Dictionary<string, string>
                {
                    ["placeOfBirth"] = "Visual OCR",
                    ["placeOfIssue"] = "Visual OCR"
                }
            ));
        }
    }
}
