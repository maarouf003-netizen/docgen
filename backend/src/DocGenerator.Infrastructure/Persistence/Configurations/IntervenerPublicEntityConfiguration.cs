using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DocGenerator.Infrastructure.Persistence.Configurations;

public class IntervenerPublicEntityConfiguration : IEntityTypeConfiguration<IntervenerPublicEntity>
{
    public void Configure(EntityTypeBuilder<IntervenerPublicEntity> builder)
    {
        builder.ToTable("IntervenerPublicEntities");
        builder.HasKey(e => e.Id);
        // عامل مطابق لقفل الحذف المنطقي للمستند الأب
        builder.HasQueryFilter(e => e.Document == null || !e.Document.IsDeleted);
        builder.Property(e => e.Name).HasMaxLength(200);
        builder.Property(e => e.Branch).HasMaxLength(200);
        builder.Property(e => e.Governorate).HasMaxLength(100);

        // صف واحد لكل ملف: «الجهة العامة طالبة التدخل» واحدة؛ غيرها يدخل من «إضافة متدخل».
        builder.HasIndex(e => e.DocumentId).IsUnique();
        // ربط السجل المرجعي: يُفكّ الارتباط (SetNull) بحذف القيد + فهرس للتصفية.
        builder.HasIndex(e => e.RegistryId);
        builder.Property(e => e.RegistryId);

        builder.HasOne(e => e.Document)
            .WithMany(d => d.IntervenerPublicEntities)
            .HasForeignKey(e => e.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(e => e.Registry)
            .WithMany()
            .HasForeignKey(e => e.RegistryId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
