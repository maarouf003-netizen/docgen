using System.Globalization;
using DocGenerator.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Infrastructure.Persistence;

public class DocGeneratorDbContext : DbContext
{
    public DocGeneratorDbContext(DbContextOptions<DocGeneratorDbContext> options)
        : base(options)
    {
    }

    /// <summary>للسياقات المشتقة (مثل سياق Postgres)؛ DbContextOptions&lt;T&gt; ثابتة الأنواع.</summary>
    protected DocGeneratorDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Guarantor> Guarantors => Set<Guarantor>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<AssetOwner> AssetOwners => Set<AssetOwner>();
    public DbSet<Heir> Heirs => Set<Heir>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ExecutionAction> ExecutionActions => Set<ExecutionAction>();
    public DbSet<DocumentBaseNumber> BaseNumbers => Set<DocumentBaseNumber>();
    public DbSet<DocumentAnnex> DocumentAnnexes => Set<DocumentAnnex>();
    public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>();
    public DbSet<DocumentRegistrationDate> DocumentRegistrationDates => Set<DocumentRegistrationDate>();
    public DbSet<HeadAlert> HeadAlerts => Set<HeadAlert>();
    public DbSet<HeadAlertRecipient> HeadAlertRecipients => Set<HeadAlertRecipient>();
    public DbSet<HeadAlertOutboxMessage> HeadAlertOutboxMessages => Set<HeadAlertOutboxMessage>();
    public DbSet<ExecutionApplicant> ExecutionApplicants => Set<ExecutionApplicant>();
    public DbSet<ExecutedPublicEntity> ExecutedPublicEntities => Set<ExecutedPublicEntity>();
    public DbSet<ExecutedNaturalPerson> ExecutedNaturalPersons => Set<ExecutedNaturalPerson>();
    public DbSet<DocumentOccurrence> DocumentOccurrences => Set<DocumentOccurrence>();
    public DbSet<DocumentStatusHistory> DocumentStatusHistories => Set<DocumentStatusHistory>();
    public DbSet<DocumentIntervention> DocumentInterventions => Set<DocumentIntervention>();
    public DbSet<DocumentInterventionHeir> DocumentInterventionHeirs => Set<DocumentInterventionHeir>();
    public DbSet<ApplicantPublicEntity> ApplicantPublicEntities => Set<ApplicantPublicEntity>();
    public DbSet<IntervenerPublicEntity> IntervenerPublicEntities => Set<IntervenerPublicEntity>();
    public DbSet<IntervenerParty> IntervenerParties => Set<IntervenerParty>();
    public DbSet<DocumentAssignment> DocumentAssignments => Set<DocumentAssignment>();
    public DbSet<DocumentDelegation> DocumentDelegations => Set<DocumentDelegation>();
    public DbSet<DelegationAsset> DelegationAssets => Set<DelegationAsset>();
    public DbSet<DelegationAssetReservation> DelegationAssetReservations => Set<DelegationAssetReservation>();
    public DbSet<DocumentAppeal> DocumentAppeals => Set<DocumentAppeal>();
    public DbSet<AppealAction> AppealActions => Set<AppealAction>();
    public DbSet<AppealBaseNumber> AppealBaseNumbers => Set<AppealBaseNumber>();
    public DbSet<ReviewLetter> ReviewLetters => Set<ReviewLetter>();
    public DbSet<ReviewLetterMessage> ReviewLetterMessages => Set<ReviewLetterMessage>();
    public DbSet<Correspondence> Correspondences => Set<Correspondence>();
    public DbSet<CorrespondenceMessage> CorrespondenceMessages => Set<CorrespondenceMessage>();
    public DbSet<CorrespondenceReceipt> CorrespondenceReceipts => Set<CorrespondenceReceipt>();
    public DbSet<DocumentFieldChange> DocumentFieldChanges => Set<DocumentFieldChange>();
    public DbSet<PublicEntityGroup> PublicEntityGroups => Set<PublicEntityGroup>();
    public DbSet<PublicEntity> PublicEntities => Set<PublicEntity>();
    public DbSet<PublicEntityAlias> PublicEntityAliases => Set<PublicEntityAlias>();
    public DbSet<PublicEntityChangeEvent> PublicEntityChangeEvents => Set<PublicEntityChangeEvent>();
    public DbSet<ParentEditSuggestion> ParentEditSuggestions => Set<ParentEditSuggestion>();
    public DbSet<PersonalReminder> PersonalReminders => Set<PersonalReminder>();
    public DbSet<AppSuggestion> AppSuggestions => Set<AppSuggestion>();
    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();
    public DbSet<ExecutionCircuit> ExecutionCircuits => Set<ExecutionCircuit>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<HeadSuccession> HeadSuccessions => Set<HeadSuccession>();
    public DbSet<ForumMessage> ForumMessages => Set<ForumMessage>();
    public DbSet<ForumMessageRead> ForumMessageReads => Set<ForumMessageRead>();

    /// <summary>
    /// ضمان مركزي لنوع الزمن المخزّن: كل خصائص <c>DateTime</c> (بما فيها <c>DateTime?</c>)
    /// تمر بمحوّل <c>UtcDateTimeConverter</c> — تُقرأ كـ <c>Utc</c> وتُكتب <c>Utc</c> حصرًا.
    /// التجاوز في القاعدة يغطي <c>DocGeneratorPostgresDbContext</c> المُشتق تلقائيًا.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <summary>
    /// ضمان مركزي لعدّاد التزامن المتفائل (P0-06): كل كيان <see cref="IVersionedEntity"/>
    /// حالته <c>Modified</c> تُزاد نسخته مرة واحدة قبل الحفظ إن لم يغيّرها الكاتب صراحةً.
    /// بذلك لا تعتمد الحماية على تذكّر كل مسار كتابة لزيادة يدوية.
    /// </summary>
    /// <remarks>
    /// كُتبت التجاوزات على التحميلين المنطقيين فقط (<c>bool acceptAllChangesOnSuccess</c>)،
    /// لأن بقية التحميلات العامة تمرّ عبرهما؛ تجاوزها جميعًا كان سيضاعف الزيادة.
    /// مسارات <c>ExecuteUpdateAsync</c> تتجاوز التتبّع وتزيد النسخة صراحةً في استعلامها.
    /// </remarks>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAppendOnlyTablesNotMutated();
        BumpConcurrencyVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <inheritdoc />
    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnsureAppendOnlyTablesNotMutated();
        BumpConcurrencyVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// P0-08: سجلات التدقيق جداول **إلحاق فقط** — تُرفض أي محاولة تعديل/حذف من التطبيق
    /// قبل الوصول لقاعدة البيانات (رسالة موحدة على `SQLite` و`PostgreSQL`)، وتبقى مشغّلات
    /// القاعدة (`trg_auditlogs_no_update`/`trg_documentfieldchanges_no_delete`) طبقة ثانية
    /// تمنع أي مسار يتجاوز `EF`.
    /// </summary>
    private void EnsureAppendOnlyTablesNotMutated()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Modified or EntityState.Deleted))
                continue;
            if (entry.Entity is AuditLog or DocumentFieldChange)
                throw new DbUpdateException(
                    "سجلات التدقيق جدول إلحاق فقط — لا يُسمح بتعديلها أو حذفها");
        }
    }

    private void BumpConcurrencyVersions()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State != EntityState.Modified || entry.Entity is not IVersionedEntity)
                continue;

            var version = entry.Property(nameof(IVersionedEntity.Version));
            var original = Convert.ToInt64(version.OriginalValue, CultureInfo.InvariantCulture);
            var current = Convert.ToInt64(version.CurrentValue, CultureInfo.InvariantCulture);
            if (current == original)
                version.CurrentValue = original + 1;
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DocGeneratorDbContext).Assembly);

        // لا يتم ربط علاقة المستخدم بالوثائق: المالك إلزامي (NOT NULL) ولا يجوز حذف
        // أي مستخدم يملك ملفات؛ لا تعيين مبدئي ولا مسح تلقائي.
        modelBuilder.Entity<Document>()
            .HasOne(d => d.CreatedBy)
            .WithMany(u => u.Documents)
            .HasForeignKey(d => d.CreatedById)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // ADR-0001: نموذج واحد بصياغة PostgreSQL — لا فروق مزوّد.
        // فهرس فريد جزئي على DedupeKey للتنبيهات النشطة.
        modelBuilder.Entity<HeadAlert>()
            .HasIndex(a => a.DedupeKey)
            .HasDatabaseName("UX_HeadAlerts_DedupeKey_Active")
            .IsUnique()
            .HasFilter("\"DedupeKey\" IS NOT NULL AND \"IsArchived\" = false");

        // P0-07: ضابط بنيوي آمن لكل كيان يحمل عدّاد التزامن — النسخة لا تكون سالبة
        // (حماية من كتابة خام/استعادة جزئية تُفسد دلالة الرمز). يُطبَّق مركزيًا هنا
        // حتى يشمل أي كيان `IVersionedEntity` جديد تلقائيًا.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(IVersionedEntity).IsAssignableFrom(entityType.ClrType))
                continue;

            var table = entityType.GetTableName();
            if (string.IsNullOrEmpty(table))
                continue;

            entityType.AddCheckConstraint($"CK_{table}_VersionNonNegative", "\"Version\" >= 0");
        }
    }
}
