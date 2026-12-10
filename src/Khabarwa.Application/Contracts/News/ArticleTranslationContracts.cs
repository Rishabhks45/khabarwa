using System.ComponentModel.DataAnnotations;
namespace Khabarwa.Application.Contracts.News;
public sealed record ArticleTranslation(string Title,string Summary,string Content);
public sealed record TranslationEditor(string OriginalTitle,string OriginalSummary,string OriginalContent,ArticleTranslation? English,int Version,bool Current);
public sealed record SaveTranslationRequest([Required,StringLength(300)]string Title,[Required,StringLength(1200)]string Summary,[Required,StringLength(50000)]string Content,[Range(1,int.MaxValue)]int Version);
public enum TranslationResult { Success,NotFound,Invalid,Conflict }
