using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DocGenerator.Architecture.Tests;

/// <summary>
/// حارس معماري (خطة إحصاءات نهاية الفترة §3.2/F10): لا تغيير حالة ملف بلا سجل تاريخي.
/// <para>
/// يُحلَّل مصدر <c>Application</c> عبر شجرة Roslyn (لا regex)، فتُلتقط كل الإسنادات إلى
/// <c>ExecStatus/ExecSubStatus/ExecutedStatus/IsDraft</c> — بما فيها الدوال
/// expression-bodied، والأنواع المتداخلة، والـobject initializers لـ<c>Document</c>،
/// واللاندات داخل الدوال. ويُشترط أن تكون الدالة الحاوية (method/constructor/local
/// function/accessor) تستدعي <c>RecordTransitionAsync</c>/<c>RecordInitialTimelineAsync</c>
/// في جسمها.
/// </para>
/// <para>
/// الاستثناءات الموثّقة محدودة بدوال مساعدة لا تعرف تاريخ الحدث وتُستدعى حصرًا من دالة
/// تسجّل السجل، أو مخطّط حقول خالص — بمفتاح (ملف، نوع، دالة) لا باسم الدالة وحده.
/// </para>
/// </summary>
public class DocumentStatusWriteBoundaryTests
{
    private static readonly HashSet<string> StatusFieldNames = new(StringComparer.Ordinal)
    {
        "ExecStatus", "ExecSubStatus", "ExecutedStatus", "IsDraft",
    };

    private static readonly HashSet<string> WriterMethodNames = new(StringComparer.Ordinal)
    {
        "RecordTransitionAsync", "RecordInitialTimelineAsync",
    };

    /// <summary>
    /// استثناءات موثّقة: (الملف، النوع، الدالة) — دوال تحوّل الحالة لكنها لا تعرف تاريخ
    /// الحدث وتُستدعى من دالة تسجّل السجل، أو مخطّط حقول خالص.
    /// </summary>
    private static readonly Dictionary<(string File, string Type, string Method), string> AllowedMethods = new()
    {
        [("DocumentUpsertMapper.cs", "DocumentUpsertMapper", "ApplyRequest")] =
            "مخطّط حقول خالص: يستدعيه CreateDocumentCommand/UpdateDocumentCommand وكلاهما يسجّل السجل بعد الحفظ.",
        [("DocumentText.cs", "DocumentText", "FillDerivedFields")] =
            "اشتقاق حقول مشترك (منها IsDraft) يستدعيه مسارا الإنشاء/التعديل (يسجّلان) ومرآة الإنابة (حقول لا تغيّر حالة ملف تسجيلًا فعليًا).",
        [("DocumentListDtos.cs", "DocumentListRow", "ToDocumentStub")] =
            "بناء كيان Document مؤقت غير متتبَّع لعرض DTO — لا كتابة ولا تغيير حالة محفوظ.",
        [("DocumentStatusRules.cs", "DocumentStatusRules", "InheritDeferredInto")] =
            "تحويل حالة مناب مساعد؛ يُستدعى من ApplyDelegationInheritanceOrRecoveryAsync التي تسجّل السجل.",
        [("DocumentStatusRules.cs", "DocumentStatusRules", "RecoverTarget")] =
            "تحويل حالة مناب مساعد؛ يُستدعى من ApplyDelegationInheritanceOrRecoveryAsync التي تسجّل السجل.",
        [("DocumentStatusRules.cs", "DocumentStatusRules", "RevertTargetStatus")] =
            "تحويل حالة مناب مساعد؛ يُستدعى من ApplyDelegationInheritanceOrRecoveryAsync التي تسجّل السجل.",
    };

    [Fact]
    public void EveryStatusAssignment_IsInsideAMethodThatRecordsHistory()
    {
        var applicationDirectory = RepositoryLayout.ProjectSourceDirectory("DocGenerator.Application");
        var sourceFiles = RepositoryLayout.EnumerateSourceFiles(applicationDirectory);
        Assert.NotEmpty(sourceFiles);

        var violations = new List<string>();
        foreach (var sourceFile in sourceFiles)
        {
            var fileName = Path.GetFileName(sourceFile);
            var source = File.ReadAllText(sourceFile);
            foreach (var violation in AnalyzeSource(fileName, source))
                violations.Add($"{Path.GetRelativePath(applicationDirectory, sourceFile)}:{violation}");
        }

        Assert.True(
            violations.Count == 0,
            "كل إسناد لحالة ملف (ExecStatus/ExecSubStatus/ExecutedStatus/IsDraft) يجب أن يقع داخل دالة "
            + "تستدعي كاتب سجل الحالات (RecordTransitionAsync/RecordInitialTimelineAsync) في جسمها نفسه — "
            + "فلا تغيير حالة بلا سجل تاريخي، ولا يكفي وجود الكاتب في دالة أخرى بالملف."
            + Environment.NewLine
            + string.Join(Environment.NewLine, violations));
    }

    /// <summary>يفحص ملفًا واحدًا عبر Roslyn ويعيد المخالفات بصيغة «سطر: [نوع.دالة] نص».</summary>
    internal static List<string> AnalyzeSource(string fileName, string source)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var violations = new List<string>();

        foreach (var assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if (!IsStatusAssignment(assignment))
                continue;

            var owner = FindOwningExecutableMember(assignment);
            var location = $"{assignment.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
            if (owner is null)
            {
                violations.Add($"{location}: إسناد حالة خارج أي دالة تنفيذية — {assignment}");
                continue;
            }

            if (ContainsHistoryWriter(owner, assignment))
                continue;

            var (typeName, methodName) = NamesOf(owner);
            if (AllowedMethods.ContainsKey((fileName, typeName, methodName)))
                continue;

            violations.Add($"{location}: [{typeName}.{methodName}] {assignment}");
        }

        return violations;
    }

    private static bool IsStatusAssignment(AssignmentExpressionSyntax assignment) => assignment.Left switch
    {
        // doc.ExecStatus = ... / target.ExecutedStatus = ... / d.IsDraft = ...
        MemberAccessExpressionSyntax member => StatusFieldNames.Contains(member.Name.Identifier.ValueText),
        // tuple deconstruction: (doc.IsDraft, doc.ExecStatus) = ...
        TupleExpressionSyntax tuple => tuple.Arguments.Any(argument =>
            argument.Expression is MemberAccessExpressionSyntax tupleMember
            && StatusFieldNames.Contains(tupleMember.Name.Identifier.ValueText)),
        // object initializer فقط داخل Document/new() من نوع Document (لا مخطّطات DTO).
        IdentifierNameSyntax identifier => StatusFieldNames.Contains(identifier.Identifier.ValueText)
            && IsInsideDocumentInitializer(assignment),
        _ => false,
    };

    private static bool IsInsideDocumentInitializer(AssignmentExpressionSyntax assignment)
    {
        var initializer = assignment.Ancestors().OfType<InitializerExpressionSyntax>().FirstOrDefault();
        return initializer?.Parent switch
        {
            ObjectCreationExpressionSyntax creation => IsDocumentType(creation.Type),
            // target-typed new() { IsDraft = ... } — النوع من إعلان المتغير/الإرجاع.
            ImplicitObjectCreationExpressionSyntax implicitCreation => IsTargetTypedDocument(implicitCreation),
            _ => false,
        };
    }

    private static bool IsTargetTypedDocument(ImplicitObjectCreationExpressionSyntax creation)
    {
        var declarator = creation.Ancestors().OfType<VariableDeclaratorSyntax>().FirstOrDefault();
        if (declarator?.Parent is VariableDeclarationSyntax declaration)
            return IsDocumentType(declaration.Type);

        // حقل/خاصية: public Document D { get; set; } = new() { ... };
        var property = creation.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
        if (property is not null)
            return IsDocumentType(property.Type);

        // إرجاع دالة `Document Make() => new() { ... }`.
        var method = creation.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        return method is not null && IsDocumentType(method.ReturnType);
    }

    private static bool IsDocumentType(TypeSyntax type) =>
        type is IdentifierNameSyntax id && id.Identifier.ValueText == "Document"
        || type is NullableTypeSyntax nullable && IsDocumentType(nullable.ElementType)
        || type is QualifiedNameSyntax qualified && qualified.Right.Identifier.ValueText == "Document";

    /// <summary>
    /// الدالة التنفيذية الحاوية: method/constructor/local function/accessor. اللاندات لا
    /// تُعدّ حاويات مستقلة (تُنسب إلى الدالة الأم) حتى لا يفلت إسناد داخلها من فحص الكاتب.
    /// </summary>
    private static SyntaxNode? FindOwningExecutableMember(SyntaxNode node)
        => node.Ancestors().FirstOrDefault(ancestor => ancestor is
            MethodDeclarationSyntax
            or ConstructorDeclarationSyntax
            or DestructorDeclarationSyntax
            or OperatorDeclarationSyntax
            or ConversionOperatorDeclarationSyntax
            or LocalFunctionStatementSyntax
            or AccessorDeclarationSyntax);

    private static bool ContainsHistoryWriter(SyntaxNode owner, AssignmentExpressionSyntax assignment)
    {
        // داخل lambda: الكاتب يجب أن يكون في نفس الـlambda (لا في الفرع الأم فقط)،
        // وإلا مرّ إسناد كائن آخر بلا سجل لأن الدالة تسجّل كائنًا مختلفًا.
        var scope = (SyntaxNode?)assignment.Ancestors()
            .OfType<AnonymousFunctionExpressionSyntax>()
            .FirstOrDefault() ?? owner;

        return scope.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(invocation =>
            WriterMethodNames.Contains(InvokedName(invocation)));
    }

    private static string InvokedName(InvocationExpressionSyntax invocation) => invocation.Expression switch
    {
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        GenericNameSyntax generic => generic.Identifier.ValueText,
        _ => string.Empty,
    };

    private static (string TypeName, string MethodName) NamesOf(SyntaxNode owner)
    {
        var typeName = owner.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText
            ?? "(top-level)";

        var methodName = owner switch
        {
            MethodDeclarationSyntax method => method.Identifier.ValueText,
            ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText,
            DestructorDeclarationSyntax destructor => destructor.Identifier.ValueText,
            OperatorDeclarationSyntax => "operator",
            ConversionOperatorDeclarationSyntax => "operator",
            LocalFunctionStatementSyntax local => local.Identifier.ValueText,
            AccessorDeclarationSyntax accessor => accessor.Keyword.ValueText,
            _ => owner.Kind().ToString(),
        };

        return (typeName, methodName);
    }

    [Fact]
    public void Analyzer_FlagsEveryShape_WithoutWriter_AndPassesMethodWithWriter()
    {
        const string source = """
            public class Sample
            {
                public void Leaks()
                {
                    doc.ExecStatus = "";
                }

                public void Records()
                {
                    doc.IsDraft = false;
                    _statusHistory.RecordTransitionAsync(doc, before, write, ct);
                }

                public void ExpressionLeak() => doc.ExecSubStatus = null;

                public void InitializerLeak()
                {
                    var d = new Document { IsDraft = false, ExecStatus = "" };
                }

                public class Nested
                {
                    public void NestedLeak()
                    {
                        doc.ExecutedStatus = "";
                    }
                }

                public void TupleLeak()
                {
                    (doc.IsDraft, doc.ExecStatus) = (false, "");
                }

                public void TargetTypedLeak()
                {
                    Document d = new() { IsDraft = false };
                }

                public void LambdaLeak()
                {
                    _statusHistory.RecordTransitionAsync(doc, before, write, ct);
                    Action a = () => other.ExecStatus = "";
                }

                public Document Stub { get; set; } = new() { IsDraft = false };
            }
            """;

        var violations = AnalyzeSource("Sample.cs", source);

        Assert.Equal(9, violations.Count);
        Assert.Contains(violations, v => v.Contains("[Sample.Leaks]", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("[Sample.ExpressionLeak]", StringComparison.Ordinal));
        Assert.Equal(2, violations.Count(v => v.Contains("[Sample.InitializerLeak]", StringComparison.Ordinal)));
        Assert.Contains(violations, v => v.Contains("[Nested.NestedLeak]", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("[Sample.TupleLeak]", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("[Sample.TargetTypedLeak]", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("[Sample.LambdaLeak]", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("خارج أي دالة تنفيذية", StringComparison.Ordinal));
        Assert.DoesNotContain(violations, v => v.Contains("[Sample.Records]", StringComparison.Ordinal));
    }

    [Fact]
    public void Analyzer_IgnoresDtoObjectInitializers_AndUsesTypeScopedAllowlist()
    {
        const string dtoSource = """
            public record DocumentResponse
            {
                public bool IsDraft { get; set; }
                public string? ExecStatus { get; set; }

                public static DocumentResponse From(Document d) => new()
                {
                    IsDraft = d.IsDraft,
                    ExecStatus = d.ExecStatus,
                };

                public static DocumentResponse Copy(DocumentResponse response) => response with
                {
                    IsDraft = false,
                };
            }
            """;

        Assert.Empty(AnalyzeSource("DocumentDtos.cs", dtoSource));

        const string allowedSource = """
            public static class DocumentText
            {
                public static void FillDerivedFields(Document doc)
                {
                    doc.IsDraft = false;
                }
            }
            """;

        Assert.Empty(AnalyzeSource("DocumentText.cs", allowedSource));
        Assert.Single(AnalyzeSource("Other.cs", allowedSource));
    }
}
