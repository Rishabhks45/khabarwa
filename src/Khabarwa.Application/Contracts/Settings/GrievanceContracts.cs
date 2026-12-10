using System.ComponentModel.DataAnnotations;
namespace Khabarwa.Application.Contracts.Settings;
public sealed record SubmitGrievanceRequest([Required,StringLength(254)]string Email,[Required,RegularExpression("^(Correction|Grievance)$")]string Kind,
    [Required,StringLength(4000,MinimumLength=20)]string Message,[StringLength(200)]string? ArticleSlug);
public sealed record GrievanceReceipt(string Reference,string Status,DateTimeOffset CreatedAt);
public sealed record TrackGrievanceRequest([Required,StringLength(68,MinimumLength=68)]string Reference);
public sealed record PublicGrievanceStatus(string Status,DateTimeOffset CreatedAt,DateTimeOffset UpdatedAt);
public sealed record GrievanceItem(Guid Id,Guid? ArticleId,string? ArticleTitle,string Email,string Kind,string Message,string Status,string Resolution,DateTimeOffset CreatedAt,DateTimeOffset UpdatedAt,int Version);
public sealed record GrievancePage(IReadOnlyList<GrievanceItem> Items,int Total,int Page,int PageSize);
public sealed record GrievanceEventItem(string Status,string Note,DateTimeOffset CreatedAt);
public sealed record ResolveGrievanceRequest([Required,RegularExpression("^(InReview|Resolved|Rejected)$")]string Status,[Required,StringLength(2000)]string Note,int Version);
public sealed record AddCorrectionRequest([Required,StringLength(2000,MinimumLength=10)]string Notice,int Version);
public enum GrievanceResult { Success,Invalid,NotFound,Conflict,Disabled,Forbidden }
