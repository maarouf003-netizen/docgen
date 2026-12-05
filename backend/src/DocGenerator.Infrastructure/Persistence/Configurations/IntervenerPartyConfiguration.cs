using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DocGenerator.Infrastructure.Persistence.Configurations;

public class IntervenerPartyConfiguration : IEntityTypeConfiguration<IntervenerParty>
{
    public void Configure(EntityTypeBuilder<IntervenerParty> builder)
    {
        builder.ToTable("IntervenerParties", table =>
        {
            // الأدوار والطبائع مجمدة قاعديًا من ثوابت الكتالوجات (PB-002).
            table.HasCheckConstraint("CK_IntervenerParties_Role",
                $"\"Role\" IN ({CheckConstraintLists.InList(IntervenerPartyRoleCatalog.OrderedRoles)})");
            table.HasCheckConstraint("CK_IntervenerParties_PartyNature",
                $"\"PartyNature\" IN ({CheckConstraintLists.InList(PartyNatureCatalog.OrderedPartyNatures)})");
        });
        builder.HasKey(p => p.Id);
        // عامل مطابق لقفل الحذف المنطقي للمستند الأب
        builder.HasQueryFilter(p => p.Document == null || !p.Document.IsDeleted);

        builder.Property(p => p.Role)
            .HasMaxLength(20)
            .IsRequired()
            .HasDefaultValue(IntervenerPartyRoleCatalog.Applicant);
        builder.Property(p => p.PartyNature)
            .HasMaxLength(20)
            .IsRequired()
            .HasDefaultValue(PartyNatureCatalog.Natural);

        builder.Property(p => p.Name).HasMaxLength(InterventionLimitsCatalog.MaxName);
        builder.Property(p => p.Father).HasMaxLength(InterventionLimitsCatalog.MaxName);
        builder.Property(p => p.Family).HasMaxLength(InterventionLimitsCatalog.MaxName);
        builder.Property(p => p.Mother).HasMaxLength(InterventionLimitsCatalog.MaxName);
        builder.Property(p => p.Birth).HasMaxLength(InterventionLimitsCatalog.MaxBirth);
        builder.Property(p => p.Register).HasMaxLength(InterventionLimitsCatalog.MaxRegister);
        builder.Property(p => p.NationalId).HasMaxLength(InterventionLimitsCatalog.MaxNationalId);
        builder.Property(p => p.AddressType).HasMaxLength(InterventionLimitsCatalog.MaxAddressType);
        builder.Property(p => p.Address).HasMaxLength(InterventionLimitsCatalog.MaxAddress);

        builder.Property(p => p.RepresentationType).HasMaxLength(30);
        builder.Property(p => p.DeceasedName).HasMaxLength(InterventionLimitsCatalog.MaxName);
        builder.Property(p => p.DeceasedFather).HasMaxLength(InterventionLimitsCatalog.MaxName);
        builder.Property(p => p.DeceasedFamily).HasMaxLength(InterventionLimitsCatalog.MaxName);

        builder.Property(p => p.RepresentativeName).HasMaxLength(InterventionLimitsCatalog.MaxName);
        builder.Property(p => p.RepresentativeFather).HasMaxLength(InterventionLimitsCatalog.MaxName);
        builder.Property(p => p.RepresentativeFamily).HasMaxLength(InterventionLimitsCatalog.MaxName);
        builder.Property(p => p.RepresentativeCapacity).HasMaxLength(InterventionLimitsCatalog.MaxRepresentativeCapacity);
        builder.Property(p => p.RepresentativeAddressType).HasMaxLength(InterventionLimitsCatalog.MaxAddressType);
        builder.Property(p => p.RepresentativeAddress).HasMaxLength(InterventionLimitsCatalog.MaxAddress);

        builder.Property(p => p.EntityBranch).HasMaxLength(InterventionLimitsCatalog.MaxEntityBranch);
        builder.Property(p => p.Governorate).HasMaxLength(InterventionLimitsCatalog.MaxGovernorate);
        builder.Property(p => p.RegistrationNumber).HasMaxLength(InterventionLimitsCatalog.MaxRegistrationNumber);
        builder.Property(p => p.RepresentedBy).HasMaxLength(InterventionLimitsCatalog.MaxRepresentedBy);

        builder.HasIndex(p => p.DocumentId);
        // ربط السجل المرجعي للجهة العامة فقط: SetNull بحذف القيد + فهرس للتصفية.
        builder.HasIndex(p => p.RegistryId);

        builder.HasOne(p => p.Document)
            .WithMany(d => d.IntervenerParties)
            .HasForeignKey(p => p.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(p => p.Registry)
            .WithMany()
            .HasForeignKey(p => p.RegistryId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
