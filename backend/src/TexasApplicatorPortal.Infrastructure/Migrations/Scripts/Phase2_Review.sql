IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE TABLE [applicator_ocr_usage_logs] (
        [Id] bigint NOT NULL IDENTITY,
        [DraftId] bigint NULL,
        [UserId] bigint NOT NULL,
        [EngineUsed] nvarchar(80) NOT NULL,
        [Success] bit NOT NULL,
        [ErrorSummary] nvarchar(500) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_applicator_ocr_usage_logs] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE TABLE [applicator_users] (
        [Id] bigint NOT NULL IDENTITY,
        [Name] nvarchar(120) NOT NULL,
        [Email] nvarchar(256) NOT NULL,
        [PasswordHash] nvarchar(max) NOT NULL,
        [Role] nvarchar(32) NOT NULL DEFAULT N'Operator',
        [IsActive] bit NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_applicator_users] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE TABLE [applicator_drafts] (
        [Id] bigint NOT NULL IDENTITY,
        [ReferenceCode] nvarchar(40) NOT NULL,
        [TargetType] nvarchar(32) NOT NULL,
        [Stage] nvarchar(40) NOT NULL,
        [OperatorUserId] bigint NOT NULL,
        [CustomerEmail] nvarchar(200) NULL,
        [CustomerPhone] nvarchar(40) NULL,
        [VisaCategory] nvarchar(120) NULL,
        [VfsCenter] nvarchar(120) NULL,
        [PreferredDateFrom] date NULL,
        [PreferredDateTo] date NULL,
        [TravelDate] date NULL,
        [HotelOrHostAddress] nvarchar(400) NULL,
        [PauseReason] nvarchar(500) NULL,
        [ExternalReferenceNo] nvarchar(120) NULL,
        [Notes] nvarchar(1000) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        [CompletedAtUtc] datetime2 NULL,
        CONSTRAINT [PK_applicator_drafts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_applicator_drafts_applicator_users_OperatorUserId] FOREIGN KEY ([OperatorUserId]) REFERENCES [applicator_users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE TABLE [applicator_applicants] (
        [Id] bigint NOT NULL IDENTITY,
        [DraftId] bigint NOT NULL,
        [SortOrder] int NOT NULL,
        [Prefix] nvarchar(16) NULL,
        [FirstName] nvarchar(120) NULL,
        [LastName] nvarchar(120) NULL,
        [PassportNumber] nvarchar(32) NULL,
        [DateOfBirth] date NULL,
        [ExpiryDate] date NULL,
        [NationalityCode] nvarchar(10) NULL,
        [Nationality] nvarchar(80) NULL,
        [IssuingCountryCode] nvarchar(10) NULL,
        [Gender] nvarchar(8) NULL,
        [MrzVerified] bit NOT NULL,
        [OcrConfidence] nvarchar(20) NULL,
        [OcrWarningsJson] nvarchar(max) NULL,
        [IsHumanVerified] bit NOT NULL,
        [PassportFileName] nvarchar(255) NULL,
        [PassportFilePath] nvarchar(500) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_applicator_applicants] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_applicator_applicants_applicator_drafts_DraftId] FOREIGN KEY ([DraftId]) REFERENCES [applicator_drafts] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE TABLE [applicator_step_logs] (
        [Id] bigint NOT NULL IDENTITY,
        [DraftId] bigint NOT NULL,
        [ActorUserId] bigint NULL,
        [Stage] nvarchar(40) NOT NULL,
        [Message] nvarchar(500) NOT NULL,
        [Details] nvarchar(1000) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_applicator_step_logs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_applicator_step_logs_applicator_drafts_DraftId] FOREIGN KEY ([DraftId]) REFERENCES [applicator_drafts] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_applicator_applicants_DraftId_SortOrder] ON [applicator_applicants] ([DraftId], [SortOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_applicator_drafts_OperatorUserId_UpdatedAtUtc] ON [applicator_drafts] ([OperatorUserId], [UpdatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_applicator_drafts_ReferenceCode] ON [applicator_drafts] ([ReferenceCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_applicator_ocr_usage_logs_CreatedAtUtc] ON [applicator_ocr_usage_logs] ([CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_applicator_step_logs_DraftId_CreatedAtUtc] ON [applicator_step_logs] ([DraftId], [CreatedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_applicator_users_Email] ON [applicator_users] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224095551_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261224095551_InitialCreate', N'9.0.0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224132640_AddApplicantIssueDate'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [IssueDate] date NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224132640_AddApplicantIssueDate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261224132640_AddApplicantIssueDate', N'9.0.0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [ApplicationCountryCode] nvarchar(80) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [ApplicationFor] nvarchar(60) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [AppliedPresetId] bigint NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [AppliedPresetName] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [EntryCount] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [InvitationNumber] nvarchar(80) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [PortOfEntry] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [PurposeOfVisit] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [SaudiMission] nvarchar(160) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [SponsorIdentificationNumber] nvarchar(80) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [TransportMode] nvarchar(60) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [VisaType] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_drafts] ADD [VisaValidity] nvarchar(60) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [AddressLine1] nvarchar(250) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [AddressLine2] nvarchar(250) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [City] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [District] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [Email] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [FieldProvenanceJson] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [HasArabicPassport] bit NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [MaritalStatus] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [Occupation] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [OtherName] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [PassportType] nvarchar(60) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [PhoneCountryCode] nvarchar(16) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [PhoneNumber] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [PlaceOfBirth] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [PlaceOfIssue] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [PortOfEntry] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [PostalCode] nvarchar(32) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [PurposeOfVisit] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [Qualification] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [Religion] nvarchar(60) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [SecondName] nvarchar(120) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [SourceOfDegree] nvarchar(160) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    ALTER TABLE [applicator_applicants] ADD [TransportMode] nvarchar(60) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    CREATE TABLE [applicator_extension_pairings] (
        [Id] bigint NOT NULL IDENTITY,
        [PairingCodeHash] nvarchar(128) NOT NULL,
        [DraftId] bigint NOT NULL,
        [OperatorUserId] bigint NOT NULL,
        [ExtensionId] nvarchar(128) NULL,
        [Status] nvarchar(32) NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [ExpiresAtUtc] datetime2 NOT NULL,
        [ApprovedAtUtc] datetime2 NULL,
        [ExchangedAtUtc] datetime2 NULL,
        CONSTRAINT [PK_applicator_extension_pairings] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_applicator_extension_pairings_applicator_drafts_DraftId] FOREIGN KEY ([DraftId]) REFERENCES [applicator_drafts] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_applicator_extension_pairings_applicator_users_OperatorUserId] FOREIGN KEY ([OperatorUserId]) REFERENCES [applicator_users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    CREATE TABLE [applicator_extension_sessions] (
        [Id] bigint NOT NULL IDENTITY,
        [SessionTokenHash] nvarchar(128) NOT NULL,
        [DraftId] bigint NOT NULL,
        [OperatorUserId] bigint NOT NULL,
        [PairingId] bigint NULL,
        [ExtensionId] nvarchar(128) NULL,
        [DeviceLabel] nvarchar(120) NULL,
        [IsRevoked] bit NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [ExpiresAtUtc] datetime2 NOT NULL,
        [LastUsedAtUtc] datetime2 NULL,
        [RevokedAtUtc] datetime2 NULL,
        CONSTRAINT [PK_applicator_extension_sessions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_applicator_extension_sessions_applicator_drafts_DraftId] FOREIGN KEY ([DraftId]) REFERENCES [applicator_drafts] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_applicator_extension_sessions_applicator_users_OperatorUserId] FOREIGN KEY ([OperatorUserId]) REFERENCES [applicator_users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    CREATE TABLE [applicator_presets] (
        [Id] bigint NOT NULL IDENTITY,
        [Name] nvarchar(120) NOT NULL,
        [TargetType] nvarchar(32) NOT NULL,
        [ApplicationCountryCode] nvarchar(80) NULL,
        [VisaType] nvarchar(120) NULL,
        [EntryCount] nvarchar(40) NULL,
        [VisaValidity] nvarchar(60) NULL,
        [ApplicationFor] nvarchar(60) NULL,
        [VfsCenter] nvarchar(120) NULL,
        [SaudiMission] nvarchar(160) NULL,
        [PortOfEntry] nvarchar(120) NULL,
        [PurposeOfVisit] nvarchar(200) NULL,
        [TransportMode] nvarchar(60) NULL,
        [IsDefault] bit NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedByUserId] bigint NULL,
        [CreatedBy] nvarchar(120) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_applicator_presets] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    CREATE INDEX [IX_applicator_extension_pairings_DraftId_OperatorUserId_Status] ON [applicator_extension_pairings] ([DraftId], [OperatorUserId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    CREATE INDEX [IX_applicator_extension_pairings_OperatorUserId] ON [applicator_extension_pairings] ([OperatorUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    CREATE UNIQUE INDEX [IX_applicator_extension_pairings_PairingCodeHash] ON [applicator_extension_pairings] ([PairingCodeHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    CREATE INDEX [IX_applicator_extension_sessions_DraftId_OperatorUserId_IsRevoked] ON [applicator_extension_sessions] ([DraftId], [OperatorUserId], [IsRevoked]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    CREATE INDEX [IX_applicator_extension_sessions_OperatorUserId] ON [applicator_extension_sessions] ([OperatorUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    CREATE UNIQUE INDEX [IX_applicator_extension_sessions_SessionTokenHash] ON [applicator_extension_sessions] ([SessionTokenHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    CREATE INDEX [IX_applicator_presets_TargetType_IsActive_IsDefault] ON [applicator_presets] ([TargetType], [IsActive], [IsDefault]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261224152044_AddPhase2PresetsExtensionAndApplicantFields', N'9.0.0');
END;

COMMIT;
GO

