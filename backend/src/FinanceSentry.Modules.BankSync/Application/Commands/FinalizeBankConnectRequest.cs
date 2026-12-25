namespace FinanceSentry.Modules.BankSync.Application.Commands;

/// <summary>What a bank's callback handed the app on Accounts: the bank's one-time code and the connect flow's state.</summary>
public record FinalizeBankConnectRequest(string Code, string State);
