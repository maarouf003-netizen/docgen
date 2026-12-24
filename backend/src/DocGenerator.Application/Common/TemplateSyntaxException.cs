namespace DocGenerator.Application.Common;

/// <summary>
/// صياغة قالب Word غير صالحة: أمر شرط غير متوازن/غير معروف، أو مفتاح سياق مفقود،
/// أو رموز قالب غير مُعالَجة. استثناء صريح ليمنع تسرّب أخطاء القوالب إلى المستند الناتج.
/// </summary>
public sealed class TemplateSyntaxException : Exception
{
    public TemplateSyntaxException(string message) : base(message)
    {
    }

    public TemplateSyntaxException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
