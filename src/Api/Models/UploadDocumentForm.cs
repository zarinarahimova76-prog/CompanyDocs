using CompanyDocs.Application.Dtos;
using CompanyDocs.Domain.Enums;

namespace CompanyDocs.Api.Models;

/// <summary>Форма загрузки документа (multipart/form-data).</summary>
public sealed class UploadDocumentForm
{
    public IFormFile? File { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public DocumentCategory Category { get; set; } = DocumentCategory.General;
    public ConfidentialityLevel Confidentiality { get; set; } = ConfidentialityLevel.Internal;
    public DistributionType Distribution { get; set; } = DistributionType.SelectedUsers;
    public List<int> UserIds { get; set; } = [];
    public List<string> Roles { get; set; } = [];
    public int? DepartmentId { get; set; }
    public int? TeamId { get; set; }

    public CreateDocumentCommand ToCommand() => new()
    {
        Title = Title ?? "", Description = Description, Category = Category, Confidentiality = Confidentiality,
        Recipients = new RecipientSelection
        {
            Distribution = Distribution, UserIds = UserIds ?? [], Roles = Roles ?? [], DepartmentId = DepartmentId, TeamId = TeamId,
        },
        FileContent = File?.OpenReadStream(), FileName = File?.FileName ?? "", ContentType = File?.ContentType ?? "",
        FileLength = File?.Length ?? 0,
    };
}
