using CompanyDocs.Application.Dtos;
using CompanyDocs.Domain.Enums;
using CompanyDocs.Domain.Rules;
using FluentValidation;

namespace CompanyDocs.Application.Validators;

static class Rules
{
    public static IRuleBuilderOptions<T, string> Email<T>(this IRuleBuilder<T, string> b) =>
        b.NotEmpty().MaximumLength(256).EmailAddress().WithMessage("Некорректный email.");
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).Email();
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator() => RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(256);
}

public sealed class AcceptInvitationRequestValidator : AbstractValidator<AcceptInvitationRequest>
{
    public AcceptInvitationRequestValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(256);
        RuleFor(x => x.FullName).NotEmpty().MinimumLength(2).MaximumLength(150);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
    }
}

public sealed class CreateCompanyRequestValidator : AbstractValidator<CreateCompanyRequest>
{
    public CreateCompanyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.DirectorEmail).Email();
    }
}

public sealed class UpdateCompanyRequestValidator : AbstractValidator<UpdateCompanyRequest>
{
    public UpdateCompanyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(2000);
    }
}

public sealed class SaveDepartmentRequestValidator : AbstractValidator<SaveDepartmentRequest>
{
    public SaveDepartmentRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Description).MaximumLength(2000);
    }
}

public sealed class SaveTeamRequestValidator : AbstractValidator<SaveTeamRequest>
{
    public SaveTeamRequestValidator()
    {
        RuleFor(x => x.DepartmentId).GreaterThan(0);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
    }
}

public sealed class InviteEmployeeRequestValidator : AbstractValidator<InviteEmployeeRequest>
{
    public InviteEmployeeRequestValidator()
    {
        RuleFor(x => x.Email).Email();
        RuleFor(x => x.Role).Must(SystemRoles.IsValid).WithMessage("Неизвестная роль.");
    }
}

public sealed class UpdateEmployeeRequestValidator : AbstractValidator<UpdateEmployeeRequest>
{
    public UpdateEmployeeRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MinimumLength(2).MaximumLength(150);
        RuleFor(x => x.Position).MaximumLength(150);
    }
}

public sealed class ChangeRoleRequestValidator : AbstractValidator<ChangeRoleRequest>
{
    public ChangeRoleRequestValidator() =>
        RuleFor(x => x.Role).Must(SystemRoles.IsValid).WithMessage("Неизвестная роль.");
}

public sealed class RecipientSelectionValidator : AbstractValidator<RecipientSelection>
{
    public RecipientSelectionValidator()
    {
        RuleFor(x => x.Distribution).IsInEnum();
        RuleFor(x => x.UserIds).Must(l => l.Count <= 500).WithMessage("Не более 500 получателей за раз.");
        RuleForEach(x => x.UserIds).GreaterThan(0);
        RuleFor(x => x.Roles).Must(l => l.Count <= 20);
        RuleForEach(x => x.Roles).Must(SystemRoles.IsValid).WithMessage("Неизвестная роль: {PropertyValue}.");
        RuleFor(x => x.UserIds).NotEmpty().When(x => x.Distribution == DistributionType.SelectedUsers)
            .WithMessage("Укажите хотя бы одного получателя.");
        RuleFor(x => x.Roles).NotEmpty().When(x => x.Distribution == DistributionType.SelectedRoles)
            .WithMessage("Укажите хотя бы одну роль.");
        RuleFor(x => x.DepartmentId).NotNull().When(x => x.Distribution == DistributionType.Department)
            .WithMessage("Укажите отдел.");
        RuleFor(x => x.TeamId).NotNull().When(x => x.Distribution == DistributionType.Team)
            .WithMessage("Укажите команду.");
    }
}

public sealed class CreateDocumentCommandValidator : AbstractValidator<CreateDocumentCommand>
{
    public CreateDocumentCommandValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Confidentiality).IsInEnum();
        RuleFor(x => x.FileContent).NotNull().WithMessage("Файл не передан.");
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(260);
        RuleFor(x => x.Recipients).NotNull().SetValidator(new RecipientSelectionValidator());
    }
}

public sealed class AddCommentRequestValidator : AbstractValidator<AddCommentRequest>
{
    public AddCommentRequestValidator() => RuleFor(x => x.Text).NotEmpty().MaximumLength(2000);
}
