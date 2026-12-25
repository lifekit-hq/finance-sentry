using FinanceSentry.Modules.BankSync.Application.Commands;
using FluentValidation;

namespace FinanceSentry.Modules.BankSync.Application.Validators;

/// <summary>A TrueLayer link finishes only with both the bank's code and the flow's state.</summary>
public sealed class FinalizeTrueLayerConnectCommandValidator : AbstractValidator<FinalizeTrueLayerConnectCommand>
{
    public FinalizeTrueLayerConnectCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage("Code is required.");
        RuleFor(x => x.Reference).NotEmpty().WithMessage("State is required.");
    }
}

/// <summary>An Enable Banking consent finishes only with both the bank's code and the consent's state.</summary>
public sealed class FinalizeEnableBankingConnectCommandValidator : AbstractValidator<FinalizeEnableBankingConnectCommand>
{
    public FinalizeEnableBankingConnectCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage("Code is required.");
        RuleFor(x => x.Reference).NotEmpty().WithMessage("State is required.");
    }
}
