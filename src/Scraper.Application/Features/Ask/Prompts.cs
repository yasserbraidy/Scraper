using System.Reflection;

namespace Scraper.Application.Features.Ask;

/// <summary>
/// Prompt templates. The files live in the repository under <c>prompts/</c> (versioned by name, e.g. <c>ask.v1</c>) and are
/// embedded in the assembly so every image has them. The version is part of the cache key of every model call.
/// </summary>
public static class PromptTemplates
{
    public const string AskVersion = "ask.v1";
    public const string JudgeVersion = "judge.v1";
    public const string GroundedVersion = "grounded.v1";
    public const string MergeVersion = "merge.v1";
    public const string RerankVersion = "rerank.v1";

    private static readonly Assembly Source = typeof(PromptTemplates).Assembly;

    public static string Load(string version)
    {
        using var stream = Source.GetManifestResourceStream($"prompts/{version}.md")
                           ?? throw new InvalidOperationException($"The prompt template '{version}' is not embedded in the assembly.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    }
}
