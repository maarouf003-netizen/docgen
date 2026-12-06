using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Services;

/// <summary>
/// حلّ الربط المرجعي لأطراف صفة «الجهة العامة متدخلة»: يتحقق من وجود القيد وجهته الأم
/// ونشاطهما، ويعتمد اسم الجهة المعتمد وفرعها ومحافظتها من السجل لا من نص العميل.
/// عند التعديل تُقبل القيود الموجودة مسبقًا في الملف وإن عُطّلت لاحقًا (حفاظًا على قابلية
/// تعديل الملفات التاريخية — نفس قاعدة <see cref="DocumentInterventionRules"/>).
/// يُستدعى في مساري الإنشاء والتعديل قبل المطبع (async — المطبع خالص بلا تخزين).
/// </summary>
internal static class DocumentIntervenerRules
{
    internal static async Task<(List<IntervenerPublicEntityDto> Entities, List<IntervenerPartyDto> Parties)>
        ResolveRegistryAsync(
            IReadOnlyList<IntervenerPublicEntityDto>? entities,
            IReadOnlyList<IntervenerPartyDto>? parties,
            IReadOnlySet<int>? keepExistingIds,
            IRepository<PublicEntity> publicEntities,
            IRepository<PublicEntityGroup> publicEntityGroups,
            CancellationToken ct)
    {
        var resolvedEntities = new List<IntervenerPublicEntityDto>();
        foreach (var entity in entities ?? Array.Empty<IntervenerPublicEntityDto>())
        {
            if (entity is null)
                continue;
            if (entity.RegistryId is null)
            {
                resolvedEntities.Add(entity);
                continue;
            }

            var (name, branch, governorate) = await ResolveAsync(
                entity.RegistryId.Value, keepExistingIds, publicEntities, publicEntityGroups, ct);
            resolvedEntities.Add(entity with { Name = name, Branch = branch, Governorate = governorate });
        }

        var resolvedParties = new List<IntervenerPartyDto>();
        foreach (var party in parties ?? Array.Empty<IntervenerPartyDto>())
        {
            if (party is null)
                continue;
            // القيمة تُقيَّم بعد التشذيب كي لا يتجاوز « public » المحشوّ بمسافات فحص الربط.
            if (!PartyNatureCatalog.IsPublic(party.Nature) || party.RegistryId is null)
            {
                resolvedParties.Add(party);
                continue;
            }

            var (name, branch, governorate) = await ResolveAsync(
                party.RegistryId.Value, keepExistingIds, publicEntities, publicEntityGroups, ct);
            resolvedParties.Add(party with { Name = name, EntityBranch = branch, Governorate = governorate });
        }

        return (resolvedEntities, resolvedParties);
    }

    /// <summary>يجمّع معرّفات القيود الموجودة مسبقًا في الملف (للسماح بتعديل قيد عُطّل لاحقًا).</summary>
    internal static IReadOnlySet<int> CollectExistingRegistryIds(Document document)
    {
        var ids = new HashSet<int>();
        foreach (var entity in document.IntervenerPublicEntities)
            if (entity.RegistryId is { } id)
                ids.Add(id);
        foreach (var party in document.IntervenerParties)
            if (PartyNatureCatalog.IsPublic(party.PartyNature) && party.RegistryId is { } id)
                ids.Add(id);
        return ids;
    }

    private static async Task<(string Name, string Branch, string Governorate)> ResolveAsync(
        int registryId,
        IReadOnlySet<int>? keepExistingIds,
        IRepository<PublicEntity> publicEntities,
        IRepository<PublicEntityGroup> publicEntityGroups,
        CancellationToken ct)
    {
        var registry = await publicEntities.GetByIdAsync(registryId, ct);
        var group = registry is null
            ? null
            : await publicEntityGroups.GetByIdAsync(registry.GroupId, ct);
        var keepExisting = keepExistingIds?.Contains(registryId) == true;
        if (registry is null
            || group is null
            || (!registry.IsActive && !keepExisting)
            || (!group.IsActive && !keepExisting))
            throw new ArgumentException("اختر جهة عامة صالحة من السجل المرجعي");

        return (group.CanonicalName, registry.BranchName, registry.Governorate);
    }
}
