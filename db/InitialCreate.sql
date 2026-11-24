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
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [Organisations] (
        [OrganisationId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [Name] nvarchar(255) NOT NULL,
        [Code] nvarchar(50) NOT NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Organisations] PRIMARY KEY ([OrganisationId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [CauseOfLossCodes] (
        [CauseOfLossCodeId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [Code] nvarchar(50) NOT NULL,
        [Name] nvarchar(255) NOT NULL,
        [PerilCategory] nvarchar(50) NOT NULL,
        [Description] nvarchar(max) NULL,
        [IsActive] bit NOT NULL DEFAULT CAST(0 AS bit),
        [SortOrder] int NOT NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_CauseOfLossCodes] PRIMARY KEY ([CauseOfLossCodeId]),
        CONSTRAINT [AK_CauseOfLossCodes_OrganisationId_Code] UNIQUE ([OrganisationId], [Code]),
        CONSTRAINT [FK_CauseOfLossCodes_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [ClaimNumberSequences] (
        [ClaimNumberSequenceId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [Year] int NOT NULL,
        [LastValue] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        CONSTRAINT [PK_ClaimNumberSequences] PRIMARY KEY ([ClaimNumberSequenceId]),
        CONSTRAINT [CK_ClaimNumberSequences_LastValue] CHECK ([LastValue] BETWEEN 0 AND 9999999),
        CONSTRAINT [CK_ClaimNumberSequences_Year] CHECK ([Year] BETWEEN 2000 AND 9999),
        CONSTRAINT [FK_ClaimNumberSequences_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [ClaimStatusTransitions] (
        [ClaimStatusTransitionId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [FromStatus] nvarchar(50) NOT NULL,
        [ToStatus] nvarchar(50) NOT NULL,
        [RequiredRole] nvarchar(50) NULL,
        [RequiresReason] bit NOT NULL DEFAULT CAST(0 AS bit),
        [GuardCode] nvarchar(50) NULL,
        [Description] nvarchar(500) NULL,
        [SortOrder] int NOT NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_ClaimStatusTransitions] PRIMARY KEY ([ClaimStatusTransitionId]),
        CONSTRAINT [CK_ClaimStatusTransitions_NotSelf] CHECK ([FromStatus] <> [ToStatus]),
        CONSTRAINT [FK_ClaimStatusTransitions_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [IdempotencyRecords] (
        [IdempotencyRecordId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [IdempotencyKey] nvarchar(200) NOT NULL,
        [UserId] uniqueidentifier NULL,
        [RequestMethod] nvarchar(10) NOT NULL,
        [RequestPath] nvarchar(500) NOT NULL,
        [RequestHash] nvarchar(64) NOT NULL,
        [ResponseStatusCode] int NULL,
        [ResponseBody] nvarchar(max) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [CompletedAt] datetimeoffset NULL,
        [ExpiresAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        CONSTRAINT [PK_IdempotencyRecords] PRIMARY KEY ([IdempotencyRecordId]),
        CONSTRAINT [FK_IdempotencyRecords_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [Policies] (
        [PolicyId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [PolicyNumber] nvarchar(50) NOT NULL,
        [ClientName] nvarchar(255) NOT NULL,
        [EffectiveDate] date NOT NULL,
        [ExpirationDate] date NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [CoverageTypes] nvarchar(max) NOT NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Policies] PRIMARY KEY ([PolicyId]),
        CONSTRAINT [CK_Policies_Period] CHECK ([ExpirationDate] >= [EffectiveDate]),
        CONSTRAINT [FK_Policies_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [Users] (
        [UserId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [UserName] nvarchar(100) NOT NULL,
        [DisplayName] nvarchar(255) NOT NULL,
        [Email] nvarchar(255) NULL,
        [Role] nvarchar(50) NOT NULL,
        [IsActive] bit NOT NULL DEFAULT CAST(0 AS bit),
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([UserId]),
        CONSTRAINT [FK_Users_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [Claims] (
        [ClaimId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [ClaimNumber] nvarchar(50) NOT NULL,
        [PolicyId] uniqueidentifier NULL,
        [PolicyNumber] nvarchar(50) NULL,
        [ClientName] nvarchar(255) NULL,
        [ClaimType] nvarchar(50) NULL,
        [Status] nvarchar(50) NOT NULL,
        [Severity] nvarchar(50) NULL,
        [ReportedDate] datetimeoffset NOT NULL,
        [AssignedHandlerId] uniqueidentifier NULL,
        [ClosedAt] datetimeoffset NULL,
        [ClosureReason] nvarchar(max) NULL,
        [ReserveLimitOverride] bit NOT NULL DEFAULT CAST(0 AS bit),
        [ReserveLimitOverrideByUserId] uniqueidentifier NULL,
        [ReserveLimitOverrideAt] datetimeoffset NULL,
        [Notes] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        [RowVer] rowversion NOT NULL,
        CONSTRAINT [PK_Claims] PRIMARY KEY ([ClaimId]),
        CONSTRAINT [CK_Claims_ClaimNumber_Format] CHECK ([ClaimNumber] LIKE 'CLM-[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9][0-9][0-9][0-9]'),
        CONSTRAINT [FK_Claims_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Claims_Policies_PolicyId] FOREIGN KEY ([PolicyId]) REFERENCES [Policies] ([PolicyId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Claims_Users_AssignedHandlerId] FOREIGN KEY ([AssignedHandlerId]) REFERENCES [Users] ([UserId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Claims_Users_ReserveLimitOverrideByUserId] FOREIGN KEY ([ReserveLimitOverrideByUserId]) REFERENCES [Users] ([UserId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [ClaimAuditLog] (
        [AuditLogId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [ClaimId] uniqueidentifier NOT NULL,
        [EventType] nvarchar(100) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [OldValue] nvarchar(max) NULL,
        [NewValue] nvarchar(max) NULL,
        [RelatedEntityId] uniqueidentifier NULL,
        [RelatedEntityType] nvarchar(100) NULL,
        [CorrelationId] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [CreatedByUserId] uniqueidentifier NULL,
        CONSTRAINT [PK_ClaimAuditLog] PRIMARY KEY ([AuditLogId]),
        CONSTRAINT [FK_ClaimAuditLog_Claims_ClaimId] FOREIGN KEY ([ClaimId]) REFERENCES [Claims] ([ClaimId]),
        CONSTRAINT [FK_ClaimAuditLog_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [ClaimDocuments] (
        [ClaimDocumentId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [ClaimId] uniqueidentifier NOT NULL,
        [DocumentType] nvarchar(100) NOT NULL,
        [DocumentName] nvarchar(255) NOT NULL,
        [BlobPath] nvarchar(500) NOT NULL,
        [ContentType] nvarchar(100) NOT NULL,
        [FileSizeBytes] bigint NOT NULL,
        [UploadedAt] datetimeoffset NOT NULL,
        [UploadedByUserId] uniqueidentifier NULL,
        [Notes] nvarchar(500) NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_ClaimDocuments] PRIMARY KEY ([ClaimDocumentId]),
        CONSTRAINT [CK_ClaimDocuments_FileSize] CHECK ([FileSizeBytes] >= 0),
        CONSTRAINT [FK_ClaimDocuments_Claims_ClaimId] FOREIGN KEY ([ClaimId]) REFERENCES [Claims] ([ClaimId]) ON DELETE CASCADE,
        CONSTRAINT [FK_ClaimDocuments_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ClaimDocuments_Users_UploadedByUserId] FOREIGN KEY ([UploadedByUserId]) REFERENCES [Users] ([UserId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [ClaimParties] (
        [ClaimPartyId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [ClaimId] uniqueidentifier NOT NULL,
        [PartyRole] nvarchar(50) NOT NULL,
        [PartyType] nvarchar(20) NOT NULL,
        [FirstName] nvarchar(100) NULL,
        [LastName] nvarchar(100) NULL,
        [CompanyName] nvarchar(255) NULL,
        [Email] nvarchar(255) NULL,
        [Phone] nvarchar(50) NULL,
        [Notes] nvarchar(max) NULL,
        [IsActive] bit NOT NULL DEFAULT CAST(0 AS bit),
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_ClaimParties] PRIMARY KEY ([ClaimPartyId]),
        CONSTRAINT [CK_ClaimParties_Name] CHECK (([PartyType] = 'Person' AND ([FirstName] IS NOT NULL OR [LastName] IS NOT NULL)) OR ([PartyType] = 'Company' AND [CompanyName] IS NOT NULL)),
        CONSTRAINT [FK_ClaimParties_Claims_ClaimId] FOREIGN KEY ([ClaimId]) REFERENCES [Claims] ([ClaimId]) ON DELETE CASCADE,
        CONSTRAINT [FK_ClaimParties_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [ClaimReserveComponents] (
        [ReserveComponentId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [ClaimId] uniqueidentifier NOT NULL,
        [Component] nvarchar(50) NOT NULL,
        [CurrentAmount] decimal(19,4) NOT NULL DEFAULT 0.0,
        [LastChangeSequence] int NOT NULL DEFAULT 0,
        [Status] nvarchar(50) NOT NULL,
        [Notes] nvarchar(max) NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        [RowVer] rowversion NOT NULL,
        CONSTRAINT [PK_ClaimReserveComponents] PRIMARY KEY ([ReserveComponentId]),
        CONSTRAINT [CK_ClaimReserveComponents_CurrentAmount] CHECK ([CurrentAmount] >= 0 OR [Component] = 'SubrogationRecoverable'),
        CONSTRAINT [CK_ClaimReserveComponents_LastChangeSequence] CHECK ([LastChangeSequence] >= 0),
        CONSTRAINT [FK_ClaimReserveComponents_Claims_ClaimId] FOREIGN KEY ([ClaimId]) REFERENCES [Claims] ([ClaimId]) ON DELETE CASCADE,
        CONSTRAINT [FK_ClaimReserveComponents_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [ClaimRiskObjects] (
        [ClaimRiskObjectId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [ClaimId] uniqueidentifier NOT NULL,
        [AssetType] nvarchar(50) NOT NULL,
        [AssetDescription] nvarchar(500) NOT NULL,
        [DamageDescription] nvarchar(max) NULL,
        [AssetReference] nvarchar(255) NULL,
        [IsPrimary] bit NOT NULL DEFAULT CAST(0 AS bit),
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_ClaimRiskObjects] PRIMARY KEY ([ClaimRiskObjectId]),
        CONSTRAINT [FK_ClaimRiskObjects_Claims_ClaimId] FOREIGN KEY ([ClaimId]) REFERENCES [Claims] ([ClaimId]) ON DELETE CASCADE,
        CONSTRAINT [FK_ClaimRiskObjects_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [ClaimValidationIssues] (
        [ClaimValidationIssueId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [ClaimId] uniqueidentifier NOT NULL,
        [RuleCode] nvarchar(50) NOT NULL,
        [Field] nvarchar(100) NULL,
        [Severity] nvarchar(50) NOT NULL,
        [Message] nvarchar(1000) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [ResolvedByUserId] uniqueidentifier NULL,
        [ResolvedAt] datetimeoffset NULL,
        [ResolutionNote] nvarchar(1000) NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_ClaimValidationIssues] PRIMARY KEY ([ClaimValidationIssueId]),
        CONSTRAINT [FK_ClaimValidationIssues_Claims_ClaimId] FOREIGN KEY ([ClaimId]) REFERENCES [Claims] ([ClaimId]) ON DELETE CASCADE,
        CONSTRAINT [FK_ClaimValidationIssues_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ClaimValidationIssues_Users_ResolvedByUserId] FOREIGN KEY ([ResolvedByUserId]) REFERENCES [Users] ([UserId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [LossEvents] (
        [LossEventId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [ClaimId] uniqueidentifier NOT NULL,
        [LossDate] datetimeoffset NOT NULL,
        [LossDescription] nvarchar(max) NOT NULL,
        [LossLocation] nvarchar(500) NULL,
        [CauseOfLossCode] nvarchar(50) NOT NULL,
        [EstimatedLossAmount] decimal(19,4) NULL,
        [ReportDate] datetimeoffset NOT NULL,
        [PoliceReportNumber] nvarchar(100) NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [DeletedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_LossEvents] PRIMARY KEY ([LossEventId]),
        CONSTRAINT [CK_LossEvents_EstimatedLossAmount] CHECK ([EstimatedLossAmount] IS NULL OR [EstimatedLossAmount] >= 0),
        CONSTRAINT [FK_LossEvents_CauseOfLossCodes_OrganisationId_CauseOfLossCode] FOREIGN KEY ([OrganisationId], [CauseOfLossCode]) REFERENCES [CauseOfLossCodes] ([OrganisationId], [Code]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LossEvents_Claims_ClaimId] FOREIGN KEY ([ClaimId]) REFERENCES [Claims] ([ClaimId]) ON DELETE CASCADE,
        CONSTRAINT [FK_LossEvents_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TABLE [ReserveHistory] (
        [ReserveHistoryId] uniqueidentifier NOT NULL DEFAULT (NEWSEQUENTIALID()),
        [OrganisationId] uniqueidentifier NOT NULL,
        [ReserveComponentId] uniqueidentifier NOT NULL,
        [ClaimId] uniqueidentifier NOT NULL,
        [TransactionType] nvarchar(50) NOT NULL,
        [Amount] decimal(19,4) NOT NULL,
        [PreviousBalance] decimal(19,4) NULL,
        [NewBalance] decimal(19,4) NULL,
        [ApprovalStatus] nvarchar(50) NOT NULL,
        [RequiredApprovalRole] nvarchar(50) NULL,
        [ApprovedByUserId] uniqueidentifier NULL,
        [ApprovedAt] datetimeoffset NULL,
        [RejectedByUserId] uniqueidentifier NULL,
        [RejectedAt] datetimeoffset NULL,
        [RejectionReason] nvarchar(max) NULL,
        [CancelledAt] datetimeoffset NULL,
        [ChangeReason] nvarchar(500) NOT NULL,
        [PostingStatus] nvarchar(50) NOT NULL,
        [PostingJobId] nvarchar(100) NULL,
        [PostedAt] datetimeoffset NULL,
        [ChangeSequence] int NOT NULL,
        [IdempotencyKey] AS CONCAT(N'Reserve:', LOWER(CONVERT(NVARCHAR(36), [ReserveComponentId])), N':Change:', [ChangeSequence]) PERSISTED,
        [SubmittedByUserId] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        [UserCreated] uniqueidentifier NULL,
        [UserModified] uniqueidentifier NULL,
        CONSTRAINT [PK_ReserveHistory] PRIMARY KEY ([ReserveHistoryId]),
        CONSTRAINT [CK_ReserveHistory_Amount_NonZero] CHECK ([Amount] <> 0),
        CONSTRAINT [CK_ReserveHistory_Balance] CHECK (([PreviousBalance] IS NULL AND [NewBalance] IS NULL) OR ([PreviousBalance] IS NOT NULL AND [NewBalance] = [PreviousBalance] + [Amount])),
        CONSTRAINT [CK_ReserveHistory_ChangeSequence] CHECK ([ChangeSequence] >= 1),
        CONSTRAINT [CK_ReserveHistory_Rejection] CHECK ([ApprovalStatus] <> 'Rejected' OR ([RejectedByUserId] IS NOT NULL AND [RejectedAt] IS NOT NULL)),
        CONSTRAINT [FK_ReserveHistory_ClaimReserveComponents_ReserveComponentId] FOREIGN KEY ([ReserveComponentId]) REFERENCES [ClaimReserveComponents] ([ReserveComponentId]) ON DELETE CASCADE,
        CONSTRAINT [FK_ReserveHistory_Claims_ClaimId] FOREIGN KEY ([ClaimId]) REFERENCES [Claims] ([ClaimId]),
        CONSTRAINT [FK_ReserveHistory_Organisations_OrganisationId] FOREIGN KEY ([OrganisationId]) REFERENCES [Organisations] ([OrganisationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ReserveHistory_Users_ApprovedByUserId] FOREIGN KEY ([ApprovedByUserId]) REFERENCES [Users] ([UserId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ReserveHistory_Users_RejectedByUserId] FOREIGN KEY ([RejectedByUserId]) REFERENCES [Users] ([UserId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ReserveHistory_Users_SubmittedByUserId] FOREIGN KEY ([SubmittedByUserId]) REFERENCES [Users] ([UserId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'OrganisationId', N'Code', N'CreatedAt', N'DeletedAt', N'Name', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[Organisations]'))
        SET IDENTITY_INSERT [Organisations] ON;
    EXEC(N'INSERT INTO [Organisations] ([OrganisationId], [Code], [CreatedAt], [DeletedAt], [Name], [UpdatedAt], [UserCreated], [UserModified])
    VALUES (''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''DICEUS-DEMO'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''DICEUS Demo Insurance'', NULL, NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'OrganisationId', N'Code', N'CreatedAt', N'DeletedAt', N'Name', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[Organisations]'))
        SET IDENTITY_INSERT [Organisations] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'CauseOfLossCodeId', N'Code', N'CreatedAt', N'DeletedAt', N'Description', N'IsActive', N'Name', N'OrganisationId', N'PerilCategory', N'SortOrder', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[CauseOfLossCodes]'))
        SET IDENTITY_INSERT [CauseOfLossCodes] ON;
    EXEC(N'INSERT INTO [CauseOfLossCodes] ([CauseOfLossCodeId], [Code], [CreatedAt], [DeletedAt], [Description], [IsActive], [Name], [OrganisationId], [PerilCategory], [SortOrder], [UpdatedAt], [UserCreated], [UserModified])
    VALUES (''c3000000-0000-4000-8000-000000000001'', N''COL-FIRE'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Structure or property fire'', CAST(1 AS bit), N''Fire'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Property'', 10, NULL, NULL, NULL),
    (''c3000000-0000-4000-8000-000000000002'', N''COL-FLOOD'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''External water ingress'', CAST(1 AS bit), N''Flood'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Weather'', 20, NULL, NULL, NULL),
    (''c3000000-0000-4000-8000-000000000003'', N''COL-THEFT'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Burglary, robbery'', CAST(1 AS bit), N''Theft'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Crime'', 30, NULL, NULL, NULL),
    (''c3000000-0000-4000-8000-000000000004'', N''COL-VEH-COL'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Collision with another vehicle or object'', CAST(1 AS bit), N''Vehicle Collision'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Auto'', 40, NULL, NULL, NULL),
    (''c3000000-0000-4000-8000-000000000005'', N''COL-VEH-COMP'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Weather, theft, vandalism'', CAST(1 AS bit), N''Vehicle Comprehensive'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Auto'', 50, NULL, NULL, NULL),
    (''c3000000-0000-4000-8000-000000000006'', N''COL-LIAB'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Bodily injury or property damage to a third party'', CAST(1 AS bit), N''Third Party Liability'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Liability'', 60, NULL, NULL, NULL),
    (''c3000000-0000-4000-8000-000000000007'', N''COL-EQUIP'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Mechanical or electrical failure'', CAST(1 AS bit), N''Equipment Breakdown'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Equipment'', 70, NULL, NULL, NULL),
    (''c3000000-0000-4000-8000-000000000008'', N''COL-WIND'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Wind, hail, hurricane'', CAST(1 AS bit), N''Wind / Storm'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Weather'', 80, NULL, NULL, NULL),
    (''c3000000-0000-4000-8000-000000000009'', N''COL-INJURY'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Injury to the claimant'', CAST(1 AS bit), N''Bodily Injury'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Liability'', 90, NULL, NULL, NULL),
    (''c3000000-0000-4000-8000-000000000010'', N''COL-OTHER'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''For uncategorised losses'', CAST(1 AS bit), N''Other / Unknown'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''General'', 100, NULL, NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'CauseOfLossCodeId', N'Code', N'CreatedAt', N'DeletedAt', N'Description', N'IsActive', N'Name', N'OrganisationId', N'PerilCategory', N'SortOrder', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[CauseOfLossCodes]'))
        SET IDENTITY_INSERT [CauseOfLossCodes] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] ON;
    EXEC(N'INSERT INTO [ClaimStatusTransitions] ([ClaimStatusTransitionId], [CreatedAt], [DeletedAt], [Description], [FromStatus], [GuardCode], [OrganisationId], [RequiredRole], [SortOrder], [ToStatus], [UpdatedAt], [UserCreated], [UserModified])
    VALUES (''d4000000-0000-4000-8000-000000000001'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''No open Critical issues, warnings resolved or acknowledged, at least one active Claimant.'', N''Draft'', N''OPEN_CONDITIONS'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, 10, N''Open'', NULL, NULL, NULL),
    (''d4000000-0000-4000-8000-000000000002'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, NULL, N''Open'', NULL, ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, 20, N''UnderInvestigation'', NULL, NULL, NULL),
    (''d4000000-0000-4000-8000-000000000003'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''At least one reserve transaction is Approved or AutoApproved.'', N''Open'', N''HAS_APPROVED_RESERVE'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, 30, N''PendingPayment'', NULL, NULL, NULL),
    (''d4000000-0000-4000-8000-000000000004'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''CC-01..CC-04.'', N''Open'', N''CLOSURE_CONDITIONS'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, 40, N''Closed'', NULL, NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'RequiresReason', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] ON;
    EXEC(N'INSERT INTO [ClaimStatusTransitions] ([ClaimStatusTransitionId], [CreatedAt], [DeletedAt], [Description], [FromStatus], [GuardCode], [OrganisationId], [RequiredRole], [RequiresReason], [SortOrder], [ToStatus], [UpdatedAt], [UserCreated], [UserModified])
    VALUES (''d4000000-0000-4000-8000-000000000005'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, NULL, N''Open'', NULL, ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, CAST(1 AS bit), 50, N''Withdrawn'', NULL, NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'RequiresReason', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] ON;
    EXEC(N'INSERT INTO [ClaimStatusTransitions] ([ClaimStatusTransitionId], [CreatedAt], [DeletedAt], [Description], [FromStatus], [GuardCode], [OrganisationId], [RequiredRole], [SortOrder], [ToStatus], [UpdatedAt], [UserCreated], [UserModified])
    VALUES (''d4000000-0000-4000-8000-000000000006'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, NULL, N''UnderInvestigation'', NULL, ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, 60, N''Open'', NULL, NULL, NULL),
    (''d4000000-0000-4000-8000-000000000007'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, NULL, N''UnderInvestigation'', N''HAS_APPROVED_RESERVE'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, 70, N''PendingPayment'', NULL, NULL, NULL),
    (''d4000000-0000-4000-8000-000000000008'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, NULL, N''UnderInvestigation'', N''CLOSURE_CONDITIONS'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, 80, N''Closed'', NULL, NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'RequiresReason', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] ON;
    EXEC(N'INSERT INTO [ClaimStatusTransitions] ([ClaimStatusTransitionId], [CreatedAt], [DeletedAt], [Description], [FromStatus], [GuardCode], [OrganisationId], [RequiredRole], [RequiresReason], [SortOrder], [ToStatus], [UpdatedAt], [UserCreated], [UserModified])
    VALUES (''d4000000-0000-4000-8000-000000000009'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, NULL, N''UnderInvestigation'', NULL, ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, CAST(1 AS bit), 90, N''Withdrawn'', NULL, NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'RequiresReason', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] ON;
    EXEC(N'INSERT INTO [ClaimStatusTransitions] ([ClaimStatusTransitionId], [CreatedAt], [DeletedAt], [Description], [FromStatus], [GuardCode], [OrganisationId], [RequiredRole], [SortOrder], [ToStatus], [UpdatedAt], [UserCreated], [UserModified])
    VALUES (''d4000000-0000-4000-8000-000000000010'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, NULL, N''PendingPayment'', N''CLOSURE_CONDITIONS'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, 100, N''Closed'', NULL, NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'RequiresReason', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] ON;
    EXEC(N'INSERT INTO [ClaimStatusTransitions] ([ClaimStatusTransitionId], [CreatedAt], [DeletedAt], [Description], [FromStatus], [GuardCode], [OrganisationId], [RequiredRole], [RequiresReason], [SortOrder], [ToStatus], [UpdatedAt], [UserCreated], [UserModified])
    VALUES (''d4000000-0000-4000-8000-000000000011'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, NULL, N''Closed'', NULL, ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Supervisor'', CAST(1 AS bit), 110, N''Reopened'', NULL, NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'RequiresReason', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] ON;
    EXEC(N'INSERT INTO [ClaimStatusTransitions] ([ClaimStatusTransitionId], [CreatedAt], [DeletedAt], [Description], [FromStatus], [GuardCode], [OrganisationId], [RequiredRole], [SortOrder], [ToStatus], [UpdatedAt], [UserCreated], [UserModified])
    VALUES (''d4000000-0000-4000-8000-000000000012'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Applied by the system straight after Reopened (BR-ST-04).'', N''Reopened'', N''AUTOMATIC'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', NULL, 120, N''Open'', NULL, NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'ClaimStatusTransitionId', N'CreatedAt', N'DeletedAt', N'Description', N'FromStatus', N'GuardCode', N'OrganisationId', N'RequiredRole', N'SortOrder', N'ToStatus', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[ClaimStatusTransitions]'))
        SET IDENTITY_INSERT [ClaimStatusTransitions] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'PolicyId', N'ClientName', N'CoverageTypes', N'CreatedAt', N'DeletedAt', N'EffectiveDate', N'ExpirationDate', N'OrganisationId', N'PolicyNumber', N'Status', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[Policies]'))
        SET IDENTITY_INSERT [Policies] ON;
    EXEC(N'INSERT INTO [Policies] ([PolicyId], [ClientName], [CoverageTypes], [CreatedAt], [DeletedAt], [EffectiveDate], [ExpirationDate], [OrganisationId], [PolicyNumber], [Status], [UpdatedAt], [UserCreated], [UserModified])
    VALUES (''b2000000-0000-4000-8000-000000000001'', N''Meridian Transport LLC'', N''["Vehicle","Cargo"]'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, ''2024-01-01'', ''2026-12-31'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''POL-2024-001001'', N''Active'', NULL, NULL, NULL),
    (''b2000000-0000-4000-8000-000000000002'', N''Harborview Properties Inc'', N''["Property","Liability"]'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, ''2024-06-01'', ''2026-05-31'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''POL-2024-001002'', N''Expired'', NULL, NULL, NULL),
    (''b2000000-0000-4000-8000-000000000003'', N''Coastal Builders Group'', N''["Property","Equipment"]'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, ''2025-03-01'', ''2027-02-28'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''POL-2025-002001'', N''Active'', NULL, NULL, NULL),
    (''b2000000-0000-4000-8000-000000000004'', N''Stanton Medical Group'', N''["Liability","Vehicle"]'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, ''2025-01-01'', ''2026-12-31'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''POL-2025-002002'', N''Active'', NULL, NULL, NULL),
    (''b2000000-0000-4000-8000-000000000005'', N''Archived Corp'', N''["Property"]'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, ''2020-01-01'', ''2021-12-31'', ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''POL-2023-000099'', N''Expired'', NULL, NULL, NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'PolicyId', N'ClientName', N'CoverageTypes', N'CreatedAt', N'DeletedAt', N'EffectiveDate', N'ExpirationDate', N'OrganisationId', N'PolicyNumber', N'Status', N'UpdatedAt', N'UserCreated', N'UserModified') AND [object_id] = OBJECT_ID(N'[Policies]'))
        SET IDENTITY_INSERT [Policies] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'UserId', N'CreatedAt', N'DeletedAt', N'DisplayName', N'Email', N'IsActive', N'OrganisationId', N'Role', N'UpdatedAt', N'UserCreated', N'UserModified', N'UserName') AND [object_id] = OBJECT_ID(N'[Users]'))
        SET IDENTITY_INSERT [Users] ON;
    EXEC(N'INSERT INTO [Users] ([UserId], [CreatedAt], [DeletedAt], [DisplayName], [Email], [IsActive], [OrganisationId], [Role], [UpdatedAt], [UserCreated], [UserModified], [UserName])
    VALUES (''a1000000-0000-4000-8000-000000000001'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Alice Handler'', N''alice.handler@example.com'', CAST(1 AS bit), ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Handler'', NULL, NULL, NULL, N''alice.handler''),
    (''a1000000-0000-4000-8000-000000000002'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Ben Handler'', N''ben.handler@example.com'', CAST(1 AS bit), ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Handler'', NULL, NULL, NULL, N''ben.handler''),
    (''a1000000-0000-4000-8000-000000000003'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''Carol Supervisor'', N''carol.supervisor@example.com'', CAST(1 AS bit), ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Supervisor'', NULL, NULL, NULL, N''carol.supervisor''),
    (''a1000000-0000-4000-8000-000000000004'', ''2026-01-01T00:00:00.0000000+00:00'', NULL, N''David Manager'', N''david.manager@example.com'', CAST(1 AS bit), ''6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01'', N''Manager'', NULL, NULL, NULL, N''david.manager'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'UserId', N'CreatedAt', N'DeletedAt', N'DisplayName', N'Email', N'IsActive', N'OrganisationId', N'Role', N'UpdatedAt', N'UserCreated', N'UserModified', N'UserName') AND [object_id] = OBJECT_ID(N'[Users]'))
        SET IDENTITY_INSERT [Users] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CauseOfLossCodes_OrganisationId_PerilCategory_SortOrder] ON [CauseOfLossCodes] ([OrganisationId], [PerilCategory], [SortOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimAuditLog_ClaimId_CreatedAt] ON [ClaimAuditLog] ([ClaimId], [CreatedAt] DESC);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimAuditLog_ClaimId_EventType_CreatedAt] ON [ClaimAuditLog] ([ClaimId], [EventType], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimAuditLog_OrganisationId] ON [ClaimAuditLog] ([OrganisationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimDocuments_ClaimId_UploadedAt] ON [ClaimDocuments] ([ClaimId], [UploadedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimDocuments_OrganisationId] ON [ClaimDocuments] ([OrganisationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimDocuments_UploadedByUserId] ON [ClaimDocuments] ([UploadedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ClaimNumberSequences_OrganisationId_Year] ON [ClaimNumberSequences] ([OrganisationId], [Year]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimParties_ClaimId_PartyRole_IsActive] ON [ClaimParties] ([ClaimId], [PartyRole], [IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimParties_OrganisationId] ON [ClaimParties] ([OrganisationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ClaimReserveComponents_ClaimId_Component] ON [ClaimReserveComponents] ([ClaimId], [Component]) WHERE [IsDeleted] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimReserveComponents_OrganisationId] ON [ClaimReserveComponents] ([OrganisationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimRiskObjects_ClaimId] ON [ClaimRiskObjects] ([ClaimId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimRiskObjects_OrganisationId] ON [ClaimRiskObjects] ([OrganisationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Claims_AssignedHandlerId] ON [Claims] ([AssignedHandlerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Claims_OrganisationId_ClaimNumber] ON [Claims] ([OrganisationId], [ClaimNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Claims_OrganisationId_ClientName] ON [Claims] ([OrganisationId], [ClientName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Claims_OrganisationId_Status_UpdatedAt] ON [Claims] ([OrganisationId], [Status], [UpdatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Claims_PolicyId] ON [Claims] ([PolicyId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Claims_ReserveLimitOverrideByUserId] ON [Claims] ([ReserveLimitOverrideByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ClaimStatusTransitions_OrganisationId_FromStatus_ToStatus] ON [ClaimStatusTransitions] ([OrganisationId], [FromStatus], [ToStatus]) WHERE [IsDeleted] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimValidationIssues_ClaimId_Status_Severity] ON [ClaimValidationIssues] ([ClaimId], [Status], [Severity]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimValidationIssues_OrganisationId] ON [ClaimValidationIssues] ([OrganisationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ClaimValidationIssues_ResolvedByUserId] ON [ClaimValidationIssues] ([ResolvedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_IdempotencyRecords_ExpiresAt] ON [IdempotencyRecords] ([ExpiresAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_IdempotencyRecords_OrganisationId_IdempotencyKey] ON [IdempotencyRecords] ([OrganisationId], [IdempotencyKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LossEvents_ClaimId] ON [LossEvents] ([ClaimId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LossEvents_OrganisationId_CauseOfLossCode] ON [LossEvents] ([OrganisationId], [CauseOfLossCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LossEvents_OrganisationId_LossDate] ON [LossEvents] ([OrganisationId], [LossDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Organisations_Code] ON [Organisations] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Policies_OrganisationId_ClientName] ON [Policies] ([OrganisationId], [ClientName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Policies_OrganisationId_PolicyNumber] ON [Policies] ([OrganisationId], [PolicyNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReserveHistory_ApprovedByUserId] ON [ReserveHistory] ([ApprovedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_ReserveHistory_ClaimId_ApprovalStatus] ON [ReserveHistory] ([ClaimId], [ApprovalStatus]) WHERE [ApprovalStatus] = ''PendingApproval''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReserveHistory_ClaimId_CreatedAt] ON [ReserveHistory] ([ClaimId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ReserveHistory_IdempotencyKey] ON [ReserveHistory] ([IdempotencyKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReserveHistory_OrganisationId] ON [ReserveHistory] ([OrganisationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_ReserveHistory_PostingStatus] ON [ReserveHistory] ([PostingStatus]) WHERE [PostingStatus] IN (''Pending'', ''Failed'')');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReserveHistory_RejectedByUserId] ON [ReserveHistory] ([RejectedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ReserveHistory_ReserveComponentId_ChangeSequence] ON [ReserveHistory] ([ReserveComponentId], [ChangeSequence]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReserveHistory_SubmittedByUserId] ON [ReserveHistory] ([SubmittedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_OrganisationId_UserName] ON [Users] ([OrganisationId], [UserName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    CREATE TRIGGER [dbo].[TR_ClaimAuditLog_AppendOnly]
    ON [dbo].[ClaimAuditLog]
    INSTEAD OF UPDATE, DELETE
    AS
    BEGIN
        SET NOCOUNT ON;
        THROW 51000, 'ClaimAuditLog is append-only: UPDATE and DELETE are not permitted.', 1;
    END
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124080438_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261124080438_InitialCreate', N'9.0.8');
END;

COMMIT;
GO

