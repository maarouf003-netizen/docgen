using DocGenerator.Domain.Entities;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace DocGenerator.Infrastructure.Persistence;

/// <summary>
/// سياق بيانات PostgreSQL — بعد P0-02 هو سياق الهجرات الوحيد (Baseline واحد).
/// التسجيل عبر AddDbContext&lt;DocGeneratorDbContext, DocGeneratorPostgresDbContext&gt;
/// يجعل كل التبعيات القائمة تتعامل معه.
/// </summary>
public class DocGeneratorPostgresDbContext : DocGeneratorDbContext, IDataProtectionKeyContext
{
    /// <summary>
    /// حلقة مفاتيح `Data Protection` (P6-01b): تُخزَّن في القاعدة بدل حاوية
    /// عابرة، فتبقى الجلسات/الكوكيز صالحة بعد النشر أو إعادة التشغيل.
    /// </summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DocGeneratorPostgresDbContext(DbContextOptions<DocGeneratorPostgresDbContext> options)
        : base((DbContextOptions)options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // تواريخ «حرة» بنوع صريح `timestamp with time zone` على Postgres (كان النموذج
        // المشترك يعلن «datetime2» لدعم مزوّد أُزيل في P1-08)، فلا تتغيّر أنواع الأعمدة
        // في الهجرات القائمة.
        modelBuilder.Entity<Document>()
            .Property(d => d.FileReceiptDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Document>()
            .Property(d => d.ExecutedDepositDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Document>()
            .Property(d => d.ExecutedExecutionDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Document>()
            .Property(d => d.ForcibleTransferDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Document>()
            .Property(d => d.NoFundsDemandDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Document>()
            .Property(d => d.StartReferralDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Document>()
            .Property(d => d.ReferredAt)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Document>()
            .Property(d => d.RenewalFileReceiptDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Document>()
            .Property(d => d.RenewalDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Document>()
            .Property(d => d.InterventionDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Document>()
            .Property(d => d.PublicEntityLetterDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentRegistrationDate>()
            .Property(r => r.DateParsed)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentOccurrence>()
            .Property(o => o.EventDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentOccurrence>()
            .Property(o => o.ReceiptDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentBaseNumber>()
            .Property(b => b.VoidedAt)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentAssignment>()
            .Property(a => a.AssignedAt)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Asset>()
            .Property(a => a.RegistrationDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Asset>()
            .Property(a => a.LicenseDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentDelegation>()
            .Property(d => d.DelegationDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentDelegation>()
            .Property(d => d.DepositBookDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentDelegation>()
            .Property(d => d.ReturnDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentDelegation>()
            .Property(d => d.LocalAdditionLastAt)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentAppeal>()
            .Property(a => a.AppealedDecisionDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentAppeal>()
            .Property(a => a.InspectionBookDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentAppeal>()
            .Property(a => a.NoticeDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentAppeal>()
            .Property(a => a.DepositBookDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentAppeal>()
            .Property(a => a.RegistrationDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentAppeal>()
            .Property(a => a.DecisionDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentAppeal>()
            .Property(a => a.StruckOffDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentAppeal>()
            .Property(a => a.AssignedAt)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<DocumentAppeal>()
            .Property(a => a.ForwardedAt)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<HeadSuccession>()
            .Property(h => h.At)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<ReviewLetter>()
            .Property(l => l.LetterDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<ReviewLetterMessage>()
            .Property(m => m.MessageDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<Correspondence>()
            .Property(c => c.CorrespondenceDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<CorrespondenceMessage>()
            .Property(m => m.MessageDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<CorrespondenceReceipt>()
            .Property(r => r.SeenAt)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<PublicEntityChangeEvent>()
            .Property(e => e.DecreeDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<PublicEntityChangeEvent>()
            .Property(e => e.CreatedAtUtc)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<ParentEditSuggestion>()
            .Property(s => s.CreatedAtUtc)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<ParentEditSuggestion>()
            .Property(s => s.ReviewedAtUtc)
            .HasColumnType("timestamp with time zone");
        // RF-013 (INT-011): عمودا التذكير يلحقان بقية الطوابع (`datetime2` في اللقطة انحراف).
        modelBuilder.Entity<PersonalReminder>()
            .Property(r => r.DueDate)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<PersonalReminder>()
            .Property(r => r.RecurrenceEnd)
            .HasColumnType("timestamp with time zone");
        // RF-011: طوابع مفاتيح عدم التكرار تلحق بقية الطوابع.
        modelBuilder.Entity<IdempotencyKey>()
            .Property(k => k.CreatedAt)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<IdempotencyKey>()
            .Property(k => k.ExpiresAt)
            .HasColumnType("timestamp with time zone");
        // المنتدى: كل الأعمدة الزمنية `timestamptz` بلا استثناء (درس `AlignPostgresTimestampTypes`).
        modelBuilder.Entity<ForumMessage>()
            .Property(m => m.CreatedAt)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<ForumMessage>()
            .Property(m => m.EditedAtUtc)
            .HasColumnType("timestamp with time zone");
        modelBuilder.Entity<ForumMessageRead>()
            .Property(r => r.ReadAtUtc)
            .HasColumnType("timestamp with time zone");
        // P6-01b: حلقة مفاتيح Data Protection — جدول مستقل في public.
        modelBuilder.Entity<DataProtectionKey>(entity =>
        {
            entity.ToTable("DataProtectionKeys");
            entity.HasKey(k => k.Id);
        });
    }
}
