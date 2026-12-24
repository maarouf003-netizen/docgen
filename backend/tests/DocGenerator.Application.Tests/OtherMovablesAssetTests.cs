using DocGenerator.Application.Common;
using DocGenerator.Application.DTOs;
using DocGenerator.Application.Services;
using DocGenerator.Domain.Entities;
using DocGenerator.Domain.Enums;

namespace DocGenerator.Application.Tests;

/// <summary>
/// نوع «منقولات أخرى»: كتالوج النوع، بناء الكيان (حقول الوصف/الملاحظات/تاريخ الحجز/الملاك فقط
/// بلا حصة أو حقوق)، تسمية العرض، ومزامنة حقول الاستجابة.
/// </summary>
[Trait("Category", "Unit")]
public class OtherMovablesAssetTests
{
    private static AssetDto OtherMovablesDto(
        List<string>? owners = null,
        string? movableDescription = "ثلاجة كهربائية",
        string? notes = "ملاحظات المنقولات",
        string? seizureDate = "1/8/2026",
        string? shareType = "تمام العقار") => new(
            null,
            AssetKindCatalog.OtherMovables,
            owners ?? ["المدعى عليه"],
            shareType,
            null, null, null, null,
            null, null, null, null,
            null, null, null, null, null,
            null,
            null, null, null,
            notes,
            seizureDate,
            CaseNumber: "45/2026",
            RightType: RightTypeCatalog.Usufruct,
            MovableDescription: movableDescription);

    [Fact]
    public void Catalog_OtherMovables_IsValidAuctionableAndNotShareable()
    {
        Assert.True(AssetKindCatalog.IsValid(AssetKindCatalog.OtherMovables));
        Assert.Equal(AssetKindCatalog.OtherMovables, AssetKindCatalog.ToLabel(AssetKindCatalog.OtherMovables));
        Assert.True(AssetKindCatalog.IsAuctionable(AssetKindCatalog.OtherMovables));
        Assert.False(AssetKindCatalog.HasShare(AssetKindCatalog.OtherMovables));
    }

    [Fact]
    public void BuildAsset_PersistsOnlySupportedOtherMovablesFields()
    {
        var asset = DocumentText.BuildAsset(OtherMovablesDto());

        Assert.Equal(AssetKindCatalog.OtherMovables, asset.AssetKind);
        Assert.Equal("ثلاجة كهربائية", asset.MovableDescription);
        Assert.Equal("ملاحظات المنقولات", asset.Notes);
        Assert.Equal(new DateTime(2026, 8, 1), asset.SeizureDate);
        Assert.Equal(new[] { "المدعى عليه" }, asset.Owners.Select(o => o.Name).ToArray());
        // لا حصة ولا حق ولا رقم محضر لهذا النوع.
        Assert.Null(asset.ShareType);
        Assert.Null(asset.RightType);
        Assert.Null(asset.CaseNumber);
    }

    [Fact]
    public void BuildAsset_EmptyDescriptionAndShareType_StaysNull()
    {
        var asset = DocumentText.BuildAsset(OtherMovablesDto(movableDescription: "   ", shareType: null));

        Assert.Null(asset.MovableDescription);
        Assert.Null(asset.ShareType);
    }

    [Fact]
    public void BuildAsset_TrimsMovableDescription()
    {
        var asset = DocumentText.BuildAsset(OtherMovablesDto(movableDescription: "  ثلاجة كهربائية  "));

        Assert.Equal("ثلاجة كهربائية", asset.MovableDescription);
    }

    [Fact]
    public void MirrorAssetsEqual_ComparesTrimmedMovableDescription()
    {
        var a = new Asset { AssetKind = AssetKindCatalog.OtherMovables, MovableDescription = "ثلاجة" };
        var same = new Asset { AssetKind = AssetKindCatalog.OtherMovables, MovableDescription = "  ثلاجة  " };
        var changed = new Asset { AssetKind = AssetKindCatalog.OtherMovables, MovableDescription = "غسالة" };

        Assert.True(DocumentDelegationService.AssetsEqual(a, same));
        Assert.False(DocumentDelegationService.AssetsEqual(a, changed));
    }

    [Fact]
    public void BuildAsset_RejectsUnknownKind()
    {
        var request = OtherMovablesDto() with { AssetKind = "نوع غير معروف" };

        var ex = Assert.Throws<ArgumentException>(() => DocumentText.BuildAsset(request));
        Assert.Contains("نوع الأصل غير صالح", ex.Message);
    }

    [Fact]
    public void Display_OtherMovables_UsesDescriptionThenId()
    {
        var withDescription = new Asset
        {
            Id = 7,
            AssetKind = AssetKindCatalog.OtherMovables,
            MovableDescription = "  آلة خياطة  ",
        };
        var withoutDescription = new Asset
        {
            Id = 7,
            AssetKind = AssetKindCatalog.OtherMovables,
            MovableDescription = "   ",
        };

        Assert.Equal("منقولات أخرى — آلة خياطة", AssetDisplay.Label(withDescription));
        Assert.Equal("منقولات أخرى 7", AssetDisplay.Label(withoutDescription));
    }

    [Fact]
    public void DocumentResponse_MapsMovableDescription()
    {
        var document = new Document
        {
            Id = 1,
            GeneralEntitySide = GeneralEntitySideCatalog.Applicant,
            Assets =
            [
                new Asset
                {
                    Id = 3,
                    AssetKind = AssetKindCatalog.OtherMovables,
                    MovableDescription = "ثلاجة",
                    Notes = "ملاحظة",
                    Owners = [new AssetOwner { Name = "المدعى عليه", Order = 0 }],
                },
            ],
        };

        var response = DocumentResponse.FromEntity(document, 2026);

        var asset = Assert.Single(response.Assets);
        Assert.Equal(AssetKindCatalog.OtherMovables, asset.AssetKind);
        Assert.Equal("ثلاجة", asset.MovableDescription);
        Assert.Equal("ملاحظة", asset.Notes);
    }
}
