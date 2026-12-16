using Khabarwa.Application.Contracts.News;
using Khabarwa.Domain.Entities;

namespace Khabarwa.Infrastructure.Services;

internal static class ArticleTranslationHelper
{
    public static bool IsValid(ArticleTranslation translation) =>
        IsValidField(translation.Title, 300)
        && IsValidField(translation.Summary, 1200)
        && IsValidField(translation.Content, 50000);

    public static bool IsValidField(string? value, int maxLength) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= maxLength
        && !value.Contains('\0');

    public static ArticleTranslation? Read(NewsArticle article) =>
        !string.IsNullOrWhiteSpace(article.EnglishTitle)
        && !string.IsNullOrWhiteSpace(article.EnglishSummary)
        && !string.IsNullOrWhiteSpace(article.EnglishContent)
            ? new ArticleTranslation(article.EnglishTitle, article.EnglishSummary, article.EnglishContent)
            : null;

    public static bool IsCurrent(NewsArticle article) =>
        article.EnglishSourceVersion == article.Version && Read(article) is not null;

    public static void Apply(NewsArticle article, ArticleTranslation translation)
    {
        article.EnglishTitle = translation.Title.Trim();
        article.EnglishSummary = translation.Summary.Trim();
        article.EnglishContent = translation.Content.Trim();
        article.EnglishSourceVersion = article.Version;
    }
}
