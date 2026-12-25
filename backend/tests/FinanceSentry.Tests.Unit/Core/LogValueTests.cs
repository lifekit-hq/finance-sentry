namespace FinanceSentry.Tests.Unit.Core;

using FinanceSentry.Core.Utils;
using FluentAssertions;
using Xunit;

/// <summary>
/// The shared rule for a person's or a caller's value in a log line (the class CodeQL's cs/log-forging
/// rule names): a line break or other control character inside a ticker such as "MSFT\nINFO forged line"
/// is written as visible <c>\uXXXX</c> text, so the value cannot start a line of its own.
/// </summary>
public class LogValueTests
{
    [Theory]
    [InlineData("MSFT\nINFO forged line", @"MSFT\u000AINFO forged line")]
    [InlineData("MSFT\r\nINFO forged line", @"MSFT\u000D\u000AINFO forged line")]
    [InlineData("MSFT\u0085INFO forged line", @"MSFT\u0085INFO forged line")]
    [InlineData("MSFT\u2028INFO forged line", @"MSFT\u2028INFO forged line")]
    [InlineData("MSFT\u2029INFO forged line", @"MSFT\u2029INFO forged line")]
    [InlineData("MSFT\t\u001b[31mred", @"MSFT\u0009\u001B[31mred")]
    public void Escape_writes_each_line_break_and_control_character_as_visible_text(string value, string expected)
        => LogValue.Escape(value).Should().Be(expected);

    [Theory]
    [InlineData("MSFT")]
    [InlineData("BRK.B")]
    [InlineData("EUR")]
    [InlineData("Société Générale €")]
    public void Escape_leaves_text_without_control_characters_as_it_is(string value)
        => LogValue.Escape(value).Should().Be(value);

    [Fact]
    public void Escape_writes_a_date_as_an_iso_date()
        => LogValue.Escape(new DateOnly(2026, 12, 25)).Should().Be("2026-12-25");
}
