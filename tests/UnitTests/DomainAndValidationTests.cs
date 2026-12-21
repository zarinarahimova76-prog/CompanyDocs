using CompanyDocs.Application.Common;
using CompanyDocs.Application.Dtos;
using CompanyDocs.Application.Validators;
using CompanyDocs.Domain.Entities;
using CompanyDocs.Domain.Enums;

namespace CompanyDocs.UnitTests;

public class DocumentRecipientTests
{
    static readonly DateTime T0 = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Viewing_changes_status_once_and_keeps_first_timestamp()
    {
        var r = new DocumentRecipient { SentAt = T0 };
        r.MarkViewed(T0.AddHours(1));
        r.MarkViewed(T0.AddHours(2));
        Assert.Equal(DeliveryStatus.Viewed, r.Status);
        Assert.Equal(T0.AddHours(1), r.ViewedAt);
    }

    [Fact]
    public void Download_implies_view_and_acknowledge_sets_status()
    {
        var r = new DocumentRecipient { SentAt = T0 };
        r.MarkDownloaded(T0.AddMinutes(5));
        Assert.NotNull(r.ViewedAt);
        Assert.Equal(T0.AddMinutes(5), r.DownloadedAt);
        r.Acknowledge(T0.AddMinutes(9));
        Assert.Equal(DeliveryStatus.Acknowledged, r.Status);
        Assert.Equal(T0.AddMinutes(9), r.AcknowledgedAt);
    }

    [Fact]
    public void Revoked_recipient_has_no_access_and_cannot_view()
    {
        var r = new DocumentRecipient { SentAt = T0 };
        r.Revoke(T0.AddDays(1));
        Assert.False(r.HasAccess);
        Assert.Throws<InvalidOperationException>(() => r.MarkViewed(T0.AddDays(2)));
        Assert.Throws<InvalidOperationException>(() => r.MarkDownloaded(T0.AddDays(2)));
        Assert.Throws<InvalidOperationException>(() => r.Acknowledge(T0.AddDays(2)));
    }

    [Fact]
    public void Restore_gives_access_back_and_resets_history()
    {
        var r = new DocumentRecipient { SentAt = T0 };
        r.MarkDownloaded(T0.AddHours(1));
        r.Revoke(T0.AddHours(2));
        r.Restore(T0.AddHours(3));
        Assert.True(r.HasAccess);
        Assert.Equal(DeliveryStatus.Sent, r.Status);
        Assert.Null(r.ViewedAt);
        Assert.Null(r.DownloadedAt);
        Assert.Equal(T0.AddHours(3), r.SentAt);
    }
}

public class FileUploadRulesTests
{
    static readonly byte[] Pdf = "%PDF-1.7\n"u8.ToArray();
    const long Max = 25 * 1024 * 1024;

    [Fact]
    public void Valid_pdf_passes() =>
        Assert.Empty(FileUploadRules.Validate("report.pdf", "application/pdf", 100, Pdf, Max));

    [Theory]
    [InlineData("virus.exe", "application/octet-stream")]
    [InlineData("script.sh", "text/x-shellscript")]
    [InlineData("page.html", "text/html")]
    [InlineData("noextension", "application/pdf")]
    [InlineData("archive.zip", "application/zip")]
    public void Disallowed_extensions_are_rejected(string name, string mime) =>
        Assert.NotEmpty(FileUploadRules.Validate(name, mime, 100, Pdf, Max));

    [Fact]
    public void Mime_must_match_extension() =>
        Assert.NotEmpty(FileUploadRules.Validate("report.pdf", "image/png", 100, Pdf, Max));

    [Fact]
    public void Executable_disguised_as_pdf_is_rejected() =>
        Assert.NotEmpty(FileUploadRules.Validate("report.pdf", "application/pdf", 100, "MZ\x90\0"u8.ToArray(), Max));

    [Fact]
    public void Executable_disguised_as_txt_is_rejected() =>
        Assert.NotEmpty(FileUploadRules.Validate("notes.txt", "text/plain", 100, "MZ\x90\0\x03"u8.ToArray(), Max));

    [Fact]
    public void Oversized_and_empty_files_are_rejected()
    {
        Assert.NotEmpty(FileUploadRules.Validate("a.pdf", "application/pdf", Max + 1, Pdf, Max));
        Assert.NotEmpty(FileUploadRules.Validate("a.pdf", "application/pdf", 0, [], Max));
    }

    [Theory]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData(@"C:\Windows\evil.pdf", "evil.pdf")]
    [InlineData("report\u0000.pdf", "report.pdf")]
    public void Display_name_has_no_path_or_control_chars(string input, string expected) =>
        Assert.Equal(expected, FileUploadRules.SanitizeDisplayName(input));

    [Fact]
    public void Path_traversal_in_name_cannot_smuggle_extension_check()
    {
        // расширение берётся из очищенного имени, а не из «хвоста» пути
        Assert.NotEmpty(FileUploadRules.Validate("report.pdf/../evil.exe", "application/pdf", 100, Pdf, Max));
    }
}

public class ValidatorTests
{
    readonly RecipientSelectionValidator _selection = new();
    readonly CreateDocumentCommandValidator _command = new();

    [Fact]
    public void Selected_users_require_ids() =>
        Assert.False(_selection.Validate(new RecipientSelection { Distribution = DistributionType.SelectedUsers }).IsValid);

    [Fact]
    public void Selected_roles_require_known_roles()
    {
        Assert.False(_selection.Validate(new RecipientSelection { Distribution = DistributionType.SelectedRoles, Roles = ["Hacker"] }).IsValid);
        Assert.True(_selection.Validate(new RecipientSelection { Distribution = DistributionType.SelectedRoles, Roles = ["Director"] }).IsValid);
    }

    [Fact]
    public void Department_and_team_need_target()
    {
        Assert.False(_selection.Validate(new RecipientSelection { Distribution = DistributionType.Department }).IsValid);
        Assert.False(_selection.Validate(new RecipientSelection { Distribution = DistributionType.Team }).IsValid);
        Assert.True(_selection.Validate(new RecipientSelection { Distribution = DistributionType.EntireCompany }).IsValid);
    }

    [Fact]
    public void Too_many_recipients_rejected() =>
        Assert.False(_selection.Validate(new RecipientSelection
            { Distribution = DistributionType.SelectedUsers, UserIds = Enumerable.Range(1, 501).ToList() }).IsValid);

    [Fact]
    public void Document_requires_title_file_and_valid_enums()
    {
        var ok = new CreateDocumentCommand
        {
            Title = "Отчёт за квартал", FileContent = new MemoryStream([1]), FileName = "a.pdf",
            Recipients = new RecipientSelection { Distribution = DistributionType.EntireCompany },
        };
        Assert.True(_command.Validate(ok).IsValid);

        ok.Title = " ";
        Assert.False(_command.Validate(ok).IsValid);
        ok.Title = "Отчёт";
        ok.FileContent = null;
        Assert.False(_command.Validate(ok).IsValid);
        ok.FileContent = new MemoryStream([1]);
        ok.Category = (DocumentCategory)99;
        Assert.False(_command.Validate(ok).IsValid);
    }

    [Fact]
    public void Invitation_and_login_validation()
    {
        Assert.False(new InviteEmployeeRequestValidator().Validate(new InviteEmployeeRequest("not-an-email", "Employee", null, null)).IsValid);
        Assert.False(new InviteEmployeeRequestValidator().Validate(new InviteEmployeeRequest("a@b.com", "Boss", null, null)).IsValid);
        Assert.True(new InviteEmployeeRequestValidator().Validate(new InviteEmployeeRequest("a@b.com", "Employee", null, null)).IsValid);
        Assert.False(new LoginRequestValidator().Validate(new LoginRequest("", "x")).IsValid);
    }

    [Fact]
    public void Page_query_is_clamped()
    {
        var q = new PageQuery { Page = -5, PageSize = 100000 };
        Assert.Equal(1, q.Page);
        Assert.Equal(100, q.PageSize);
        Assert.Equal(0, q.Skip);
    }
}
