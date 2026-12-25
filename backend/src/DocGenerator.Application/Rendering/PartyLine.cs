namespace DocGenerator.Application.Rendering;

/// <summary>
/// سطر طرف واحد في المستند: الاسم (يُعرض عريضًا) ثم بقية العبارة (عناوين/صفة/ممثل).
/// </summary>
public sealed record PartyLine(string Name, string Details);
