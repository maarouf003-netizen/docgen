using DocGenerator.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DocGenerator.Infrastructure.Persistence.Configurations;

/// <summary>
/// مخطط سجل حالات الملف (<c>DocumentStatusHistory</c>) — فهارس as-of والحركة كما في
/// خطة إحصاءات نهاية الفترة §3.1. التواريخ: <c>EffectiveDate</c> تاريخ تقويمي محلي
/// (<c>date</c>) بلا وقت، و<c>RecordedAt</c> طابع UTC (المحوّل المركزي).
/// </summary>
public class DocumentStatusHistoryConfiguration : IEntityTypeConfiguration<DocumentStatusHistory>
{
    public void Configure(EntityTypeBuilder<DocumentStatusHistory> builder)
    {
        builder.ToTable("DocumentStatusHistory");
        builder.HasKey(h => h.Id);

        // سجل الحالة تابع للملف: يُخفى/yُحذف مع حذفه منطقيًا/فيزيائيًا.
        builder.HasQueryFilter(h => h.Document == null || !h.Document.IsDeleted);

        builder.Property(h => h.EffectiveDate).HasColumnType("date");
        builder.Property(h => h.RecordedAt).HasColumnType("timestamp with time zone");

        builder.Property(h => h.FromBucket).HasMaxLength(20);
        builder.Property(h => h.ToBucket).HasMaxLength(20).IsRequired();
        builder.Property(h => h.FromExecStatus).HasMaxLength(30);
        builder.Property(h => h.ToExecStatus).HasMaxLength(30);
        builder.Property(h => h.FromExecSubStatus).HasMaxLength(30);
        builder.Property(h => h.ToExecSubStatus).HasMaxLength(30);
        builder.Property(h => h.FromExecutedStatus).HasMaxLength(30);
        builder.Property(h => h.ToExecutedStatus).HasMaxLength(30);
        builder.Property(h => h.Side).HasMaxLength(20);
        builder.Property(h => h.Source).HasMaxLength(10).IsRequired().HasDefaultValue("system");
        builder.Property(h => h.Confidence).HasMaxLength(20).IsRequired().HasDefaultValue("exact");
        builder.Property(h => h.Reason).HasMaxLength(500);
        builder.Property(h => h.Details).HasColumnType("text");
        builder.Property(h => h.CreatedAt).HasColumnType("timestamp with time zone");
        builder.Property(h => h.UpdatedAt).HasColumnType("timestamp with time zone");

        // استعلام as-of: آخر صف ≤ نهاية الفترة لملف محدد، بترتيب حتمي.
        builder.HasIndex(h => new { h.DocumentId, h.EffectiveDate, h.Id })
            .HasDatabaseName("IX_DocumentStatusHistory_DocumentId_EffectiveDate_Id");
        // حركة الفترة: تصفية بالتاريخ الفعّال ثم السلّة (منفذ/محال/مسجلة).
        builder.HasIndex(h => new { h.EffectiveDate, h.ToBucket })
            .HasDatabaseName("IX_DocumentStatusHistory_EffectiveDate_ToBucket");
        // تصفية «إنابة منفذة» ومبالغ المناب المستبعدة.
        builder.HasIndex(h => h.SourceDelegationId)
            .HasDatabaseName("IX_DocumentStatusHistory_SourceDelegationId");

        builder.HasOne(h => h.Document)
            .WithMany(d => d.StatusHistory)
            .HasForeignKey(h => h.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(h => h.Occurrence)
            .WithMany()
            .HasForeignKey(h => h.OccurrenceId)
            .OnDelete(DeleteBehavior.SetNull);

        // صف التصحيح يشير للصف المصحَّح؛ حذف الأصل لا يحذف سجل التصحيح.
        builder.HasOne(h => h.Supersedes)
            .WithMany()
            .HasForeignKey(h => h.SupersedesId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
