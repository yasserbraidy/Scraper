using FluentValidation;
using Scraper.Application.Sites;
using Scraper.Domain.Documents;
using Scraper.Domain.Enums;

namespace Scraper.Application.Crawling;

/// <summary>Schema every cleaned document must satisfy before it is stored. A violation rejects the document.</summary>
public interface IDocumentSchemaValidator
{
    /// <returns>Human-readable violations; empty when the document is valid.</returns>
    IReadOnlyList<string> Validate(ParsedDocument document, SiteDefinition site);
}

public sealed class DocumentSchemaValidator : IDocumentSchemaValidator
{
    public const int MaxTitleLength = 500;
    public const int MaxFieldLength = 2000;

    public IReadOnlyList<string> Validate(ParsedDocument document, SiteDefinition site)
    {
        var validator = new InlineValidator<ParsedDocument>();

        validator.RuleFor(d => d.Url)
            .Must(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            .WithMessage("url must be an absolute http(s) URL");
        validator.RuleFor(d => d.Site).NotEmpty().WithMessage("site is required");
        validator.RuleFor(d => d.Title)
            .NotEmpty().WithMessage("title is empty")
            .MaximumLength(MaxTitleLength).WithMessage($"title is longer than {MaxTitleLength} characters");
        validator.RuleFor(d => d.Blocks)
            .Must(b => b.Count > 0 && b.Any(HasText)).WithMessage("document has no content blocks with text");
        validator.RuleForEach(d => d.Blocks)
            .Must(BlockIsWellFormed).WithMessage("a content block is malformed");
        validator.RuleForEach(d => d.Fields)
            .Must(f => f.Value.Length <= MaxFieldLength).WithMessage("a site-specific field is too long");

        foreach (var (name, rule) in site.Fields.Where(f => f.Value.Required))
        {
            validator.RuleFor(d => d.Fields)
                .Must(f => f.TryGetValue(name, out var v) && !string.IsNullOrWhiteSpace(v))
                .WithMessage($"required field '{name}' ({rule.Selector}) was not found");
        }

        return validator.Validate(document).Errors.Select(e => e.ErrorMessage).Distinct().ToList();
    }

    private static bool HasText(ContentBlock b) => !string.IsNullOrWhiteSpace(b.ToPlainText());

    private static bool BlockIsWellFormed(ContentBlock b) => b.Type switch
    {
        ContentBlockType.Heading => b.Level is >= 1 and <= 6 && !string.IsNullOrWhiteSpace(b.Text),
        ContentBlockType.Paragraph or ContentBlockType.Code or ContentBlockType.Quote => !string.IsNullOrWhiteSpace(b.Text),
        ContentBlockType.List => b.Items is { Count: > 0 },
        ContentBlockType.Table => b.Headers is { Count: > 0 } || b.Rows is { Count: > 0 },
        _ => false
    };
}
