using FinanceSentry.Modules.BankSync.Application.Commands;
using FinanceSentry.Modules.BankSync.Application.Validators;
using FluentAssertions;
using Xunit;

namespace FinanceSentry.Tests.Unit.BankSync.Application;

public class FinalizeBankConnectCommandValidatorTests
{
    private static readonly Guid Owner = Guid.NewGuid();

    [Theory]
    [InlineData("", "ref-1", nameof(FinalizeTrueLayerConnectCommand.Code))]
    [InlineData(" ", "ref-1", nameof(FinalizeTrueLayerConnectCommand.Code))]
    [InlineData("code-1", "", nameof(FinalizeTrueLayerConnectCommand.Reference))]
    public void TrueLayer_RefusesAMissingCodeOrState(string code, string reference, string property)
    {
        var result = new FinalizeTrueLayerConnectCommandValidator()
            .Validate(new FinalizeTrueLayerConnectCommand(Owner, reference, code));

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(property);
    }

    [Theory]
    [InlineData("", "ref-1", nameof(FinalizeEnableBankingConnectCommand.Code))]
    [InlineData("code-1", "", nameof(FinalizeEnableBankingConnectCommand.Reference))]
    [InlineData("code-1", " ", nameof(FinalizeEnableBankingConnectCommand.Reference))]
    public void EnableBanking_RefusesAMissingCodeOrState(string code, string reference, string property)
    {
        var result = new FinalizeEnableBankingConnectCommandValidator()
            .Validate(new FinalizeEnableBankingConnectCommand(Owner, reference, code));

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(property);
    }

    [Fact]
    public void BothAcceptACodeAndState()
    {
        new FinalizeTrueLayerConnectCommandValidator()
            .Validate(new FinalizeTrueLayerConnectCommand(Owner, "ref-1", "code-1")).IsValid.Should().BeTrue();
        new FinalizeEnableBankingConnectCommandValidator()
            .Validate(new FinalizeEnableBankingConnectCommand(Owner, "ref-1", "code-1")).IsValid.Should().BeTrue();
    }
}
