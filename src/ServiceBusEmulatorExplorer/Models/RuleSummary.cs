namespace ServiceBusEmulatorExplorer.Models;

/// <summary>
/// A subscription rule: filter type (True, False, Sql, Correlation), its expression and the action, if any.
/// </summary>
public sealed record RuleSummary(string Name, string FilterType, string Expression, string? Action);
