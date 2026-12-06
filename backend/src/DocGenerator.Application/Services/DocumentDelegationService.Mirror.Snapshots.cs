using DocGenerator.Application.Common;
using DocGenerator.Application.Common.Interfaces;
using DocGenerator.Application.DTOs;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Services;

public sealed partial class DocumentDelegationService
{
    /// <summary>
    /// مزامنة لقطات أصول الإنابات غير المنفذة للملف المنيب بعد تعديل أصوله: أصول الملف
    /// تُعاد بناؤها بمعرفات جديدة عند كل تعديل، فتُطابَق اللقطات مع الأصول الحالية بالنوع
    /// ثم الوصف — الأصل المطابق تمامًا (نوع + وصف) يبقى بلا تغيير، والأصل الذي تغيّر وصفه
    /// من النوع نفسه تُحدَّث لقطته وتُعلَّم بأن بياناته عُدّلت بعد التسطير (يظهر تنبيه في
    /// بطاقة «تشعبات الملف») — إلا إذا تغيّر عدد النوع (C2: تجميد — اللقطة اليتيمة تبقى
    /// كما سُطّرت سجلًا تاريخيًا مع تحذيرها في الواجهة). الإنابات المنفذة سجل نهائي
    /// بالبدل فلا تُمسّ لقطاتها.
    /// داخل معاملة المستدعي حصرًا (لا تفتح معاملة خاصة) — تُستدعى بعد حفظ المنيب.
    /// تُعيد إخطارات تعديل هوية الأصل للإنابات المعتمدة (ذات مناب) لتُطلق بعد نجاح المعاملة
    /// — محامي المناب وحده يُخطَر (لا المعلّقة بلا مناب). وتُعيد الهوية الجديدة للتسمية عبر
    /// `AssetDisplay.Label` (رقم المحضر/رقم العقار/المنطقة العقارية).
    /// </summary>
    public async Task<List<MirrorNotification>> SyncSnapshotsAsync(Document doc, CancellationToken token)
    {
        var notifications = new List<MirrorNotification>();
        var delegations = await _delegations.ListBySourceAsync(doc.Id, token);
        var pending = delegations.Where(DelegationActivityPolicy.IsLifecycleActive).ToList();
        if (pending.Count == 0)
            return notifications;

        // C2: تجميد النقل التلقائي عند تغيّر عدد النوع — لقطة يتيمة (حُذف أصلها) لا تُعاد
        // تسميتها إلى أصل آخر من النوع نفسه عند اختلاف العدد (إضافة/حذف)، بل تبقى سجلًا
        // تاريخيًا كما سُطّرت. يُسمح بالنقل فقط عند تساوي العدد (تعديل وصف بحت — آمن).
        var snapshots = pending.SelectMany(d => d.Assets).OrderBy(s => s.Id).ToList();
        var ownerBySnapshotId = new Dictionary<int, DocumentDelegation>();
        foreach (var delegation in pending)
            foreach (var snapshot in delegation.Assets)
                ownerBySnapshotId[snapshot.Id] = delegation;
        var currentByKind = doc.Assets
            .GroupBy(a => a.AssetKind)
            .ToDictionary(g => g.Key, g => g.Count());
        var frozenKinds = snapshots
            .GroupBy(s => s.AssetKind)
            .Where(g => !currentByKind.TryGetValue(g.Key, out var currentCount) || currentCount != g.Count())
            .Select(g => g.Key)
            .ToHashSet();

        // C1: الفرز بالمفتاح قبل المطابقة — حتمية أي لقطة تُطابَق/تُعاد تسميتها.
        // المطابقة على مرحلتين: (1) التطابق التام (نوع + وصف) لجميع اللقطات أولًا، فيحجز كل
        // أصلٍ غير متغيّر لقطته بالضبط؛ (2) إعادة تسمية اللقطات المتغيّرة — **فقط حين يكون
        // مرشّحها وحيدًا من النوع نفسه**. تعدّد المرشّحين غامض (لا يُعرف أي أصل يقابل أي لقطة)
        // فتبقى اللقطة كما سُطّرت بلا إخطار — فلا تبادل تسميات ولا إخطار كاذب (تكرار C2).
        var remaining = doc.Assets.OrderBy(a => a.Id).ToList();
        var changed = false;
        var adjustedLabelsByDelegation = new Dictionary<int, List<string>>();

        // المرحلة (1): التطابق التام — تحجز الأصول غير المتغيّرة قبل أي إعادة تسمية.
        var unmatched = new List<DelegationAsset>(snapshots.Count);
        foreach (var snapshot in snapshots)
        {
            var exact = remaining.FindIndex(a => a.AssetKind == snapshot.AssetKind && AssetDisplay.Label(a) == snapshot.AssetLabel);
            if (exact >= 0)
            {
                remaining.RemoveAt(exact);
                continue;
            }
            unmatched.Add(snapshot);
        }

        // المرحلة (2): إعادة تسمية اللقطة المتغيّرة فقط عند مرشّحٍ وحيدٍ من النوع نفسه.
        foreach (var snapshot in unmatched)
        {
            // C2: النوع المجمّد (تغيّر عددُه) لا يُنقَل تلقائيًا — اللقطة اليتيمة تبقى كما سُطّرت.
            if (frozenKinds.Contains(snapshot.AssetKind))
                continue;
            var candidateIndex = -1;
            var candidateCount = 0;
            for (var i = 0; i < remaining.Count; i++)
            {
                if (remaining[i].AssetKind != snapshot.AssetKind)
                    continue;
                candidateIndex = i;
                if (++candidateCount > 1)
                    break;
            }
            // غامض (أكثر من مرشّح) أو بلا مرشّح: تبقى اللقطة كما سُطّرت (سجل تاريخي) بلا إخطار.
            if (candidateCount != 1)
                continue;
            var assetLabel = AssetDisplay.Label(remaining[candidateIndex]);
            remaining.RemoveAt(candidateIndex);
            if (snapshot.AssetLabel != assetLabel)
            {
                snapshot.AssetLabel = assetLabel;
                snapshot.SnapshotAdjusted = true;
                changed = true;
                if (ownerBySnapshotId.TryGetValue(snapshot.Id, out var owner))
                {
                    if (!adjustedLabelsByDelegation.TryGetValue(owner.Id, out var labels))
                    {
                        labels = new List<string>();
                        adjustedLabelsByDelegation[owner.Id] = labels;
                    }
                    labels.Add(assetLabel);
                }
            }
        }

        if (changed)
            await _uow.SaveChangesAsync(token);

        // إخطار محامي المناب فقط (الإنابة المعتمدة ذات مناب) بتغيّر هوية الأصل موضوع إنابته.
        foreach (var delegation in pending)
        {
            if (delegation.TargetDocument is null)
                continue;
            if (!adjustedLabelsByDelegation.TryGetValue(delegation.Id, out var labels) || labels.Count == 0)
                continue;
            var target = delegation.TargetDocument;
            // ملف مناب نهائي (مشطوب/مسترد/منفذ إنابة): لا حاجة لإخطار محاميه — لا إشعار.
            if (DelegationActivityPolicy.IsTargetTerminal(target))
                continue;
            var recipientBranch = target.BranchId ?? doc.BranchId ?? delegation.ExternalBranchId;
            notifications.Add(new MirrorNotification(
                delegation.Id,
                target.CreatedById,
                recipientBranch ?? 0,
                doc.CreatedById,
                HeadAlertMessages.DelegationAssetAdjusted(new(string.Join("، ", labels))),
                HeadAlertKindCatalog.DelegationAssetAdjusted));
        }

        return notifications;
    }

    /// <summary>
    /// «الحجز والأصل بعد التسطير» على الملف المنيب (قرار المستخدم): تاريخ القاء الحجز على
    /// أصلٍ تحجبه إنابة سارية يُعدَّل فقط ولا يُحذف، وحذف صف الأصل نفسه مرفوض ما دامت
    /// الإنابة سارية. قفل خلفي مكمل لقفل الواجهة — يُطبَّق على الكتابة الجديدة فقط
    /// (لا أثر رجعي على البيانات القديمة).
    /// حارس «تاريخ القاء الحجز لا يُحذف بعد التسطير» و«المال المسطر به إنابة لا يُحذف»:
    /// أي أصلٍ مخزَّن مربوطٍ بإنابة حاجبة (مطابقة اللقطات واحد-لواحد نفسها المستعملة في
    /// حارس التسطير — عبر الحمل الداخلي المشترك) يُمنع إرساله في الطلب فارغ الحجز
    /// متى كان له حجز مخزَّن، ويُمنع غياب صفه من الطلب مطلقًا (الصف بلا معرف مطابق
    /// يُعد حذفًا مرفوضًا). تعديل قيمة الحجز بموعدٍ آخر مسموح (يُحلله البناء لاحقًا).
    /// تُجلب الإنابات مع مناباتها بقراءة مستقلة لأن قراءة التعديل لا تشمل المناب،
    /// وبدونه تُعامل المعلقة بلا مناب حاجبةً دائمًا فيُتسع القفل خطأً على المحرر منها.
    /// يُستدعى قبل الكتابة — خارج المعاملة كسائر حراس التعديل.
    /// مخاطرة متبقية موثقة ومقبولة: لا تسلسل بين تعديل المستند وتسطير إنابة متزامنين،
    /// فالتداخل اللحظي النادر يُترك لسجل التدقيق بدل حصرٍ مكلف (كسباق الحجب المحسوم بقيد فريد).
    /// </summary>
    public async Task ValidateSeizureLockAsync(
        Document doc, DocumentUpsertRequest request, CancellationToken ct)
    {
        if (doc.Delegations.Count == 0 || doc.Assets.Count == 0)
            return;

        var delegations = await _delegations.ListBySourceAsync(doc.Id, ct);
        var referencedIds = ComputeBlockedIds(doc.Assets, delegations, excludeDelegationId: null);
        if (referencedIds.Count == 0)
            return;

        // مطابقة القديم بالطلب عبر AssetDto.Id — تحفظه الواجهة عند التحميل.
        var byId = request.Assets
            .Where(re => re.Id is not null)
            .GroupBy(re => re.Id!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var deletedAssets = new List<string>();
        var clearedDates = new List<string>();
        var clearedIdentity = new List<string>();
        foreach (var stored in doc.Assets.Where(a => referencedIds.Contains(a.Id)))
        {
            if (!byId.TryGetValue(stored.Id, out var requested))
            {
                deletedAssets.Add(AssetDisplay.Label(stored));
                continue;
            }
            if (stored.SeizureDate is not null && string.IsNullOrWhiteSpace(requested.SeizureDate))
                clearedDates.Add(AssetDisplay.Label(stored));
            // هوية العقار المسطَّر به إنابة لا تُفرَّغ: رقم العقار والمنطقة العقارية شرط إلزامي
            // في أي إنابة. التعديل (تغيير القيمة) مسموح — الإفراغ فقط مرفوض.
            if (stored.AssetKind == AssetKindCatalog.RealEstate
                && ((!string.IsNullOrWhiteSpace(stored.PropertyNumber) && string.IsNullOrWhiteSpace(requested.PropertyNumber))
                    || (!string.IsNullOrWhiteSpace(stored.PropertyDistrict) && string.IsNullOrWhiteSpace(requested.PropertyDistrict))))
                clearedIdentity.Add(AssetDisplay.Label(stored));
        }

        if (deletedAssets.Count > 0)
            throw new ArgumentException($"لا يمكن حذف هذا المال لأن هناك انابة سارية: {string.Join("، ", deletedAssets)}");
        if (clearedDates.Count > 0)
            throw new ArgumentException($"لا يمكن حذف تاريخ القاء الحجز على مال مسطر به انابة: {string.Join("، ", clearedDates)}");
        if (clearedIdentity.Count > 0)
            throw new ArgumentException($"لا يمكن حذف رقم العقار أو المنطقة العقارية على مال مسطر به انابة: {string.Join("، ", clearedIdentity)}");
    }
}
