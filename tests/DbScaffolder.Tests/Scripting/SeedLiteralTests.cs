using System.Data.SqlTypes;
using DbScaffolder.Scripting;

namespace DbScaffolder.Tests.Scripting;

[Category("Unit")]
public sealed class SeedLiteralTests
{
    [Test]
    [Arguments("bit", true, "1")]
    [Arguments("tinyint", (byte)7, "7")]
    [Arguments("int", -42, "-42")]
    [Arguments("bigint", 9_000_000_000L, "9000000000")]
    [Arguments("float", 1.5, "1.5")]
    [Arguments("real", 0.25f, "0.25")]
    [Arguments("nvarchar", "O'Brien", "N'O''Brien'")]
    [Arguments("varchar", "", "N''")]
    [Arguments("varbinary", new byte[] { 0x0A, 0xFF }, "0x0AFF")]
    [Arguments("varbinary", new byte[0], "0x")]
    public async Task Format_ScalarTypes_ReturnsExpectedResult(string type, object value, string expected)
    {
        await Assert.That(SeedLiteral.Format(type, value)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("6f9619ff-8b86-d011-b42d-00c04fc964ff", "'6f9619ff-8b86-d011-b42d-00c04fc964ff'")]
    public async Task Format_UniqueIdentifier_ReturnsExpectedResult(string value, string expected)
    {
        await Assert.That(SeedLiteral.Format("uniqueidentifier", Guid.Parse(value))).IsEqualTo(expected);
    }

    [Test]
    public async Task Format_MoneyUsesDotSeparator_ReturnsExpectedResult()
    {
        await Assert.That(SeedLiteral.Format("money", 10.5m)).IsEqualTo("10.5");
    }

    [Test]
    public async Task Format_DatesDoNotDependOnLanguage_ReturnsExpectedResult()
    {
        var moment = new DateTime(2024, 3, 9, 14, 5, 7, 123, DateTimeKind.Unspecified).AddTicks(4567);

        await Assert.That(SeedLiteral.Format("date", moment)).IsEqualTo("'2024-03-09'");
        await Assert.That(SeedLiteral.Format("smalldatetime", moment)).IsEqualTo("'2024-03-09T14:05:07'");
        await Assert.That(SeedLiteral.Format("datetime", moment)).IsEqualTo("'2024-03-09T14:05:07.123'");
        await Assert.That(SeedLiteral.Format("datetime2", moment)).IsEqualTo("'2024-03-09T14:05:07.1234567'");
        await Assert.That(SeedLiteral.Format("time", new TimeSpan(0, 14, 5, 7, 123))).IsEqualTo("'14:05:07.1230000'");
        await Assert.That(SeedLiteral.Format("datetimeoffset", new DateTimeOffset(moment, TimeSpan.FromHours(-6))))
            .IsEqualTo("'2024-03-09T14:05:07.1234567-06:00'");
    }

    [Test]
    public async Task Format_DecimalKeepsAllDigitsWithADotSeparator_PreservesExpectedState()
    {
        await Assert.That(SeedLiteral.Format("decimal", new SqlDecimal(12345.6700m))).IsEqualTo("12345.6700");
        await Assert.That(SeedLiteral.Format("numeric", 3.10m)).IsEqualTo("3.10");
    }

    [Test]
    public async Task Format_LineBreaksUseNcharSoNormalizationCannotChangeData_PreservesExpectedState()
    {
        await Assert.That(SeedLiteral.Format("nvarchar", "a\r\nb")).IsEqualTo("N'a' + NCHAR(13) + NCHAR(10) + N'b'");
        await Assert.That(SeedLiteral.Format("nvarchar", "\nend")).IsEqualTo("NCHAR(10) + N'end'");
        await Assert.That(SeedLiteral.Format("nvarchar", "line\n")).IsEqualTo("N'line' + NCHAR(10)");
    }

    [Test]
    public async Task Format_LongMultilineTextStartsFromMaxToAvoidTruncation_ReturnsExpectedResult()
    {
        var text = new string('x', 2500) + "\nend";

        await Assert.That(SeedLiteral.Format("nvarchar", text)).StartsWith("CAST(N'' AS nvarchar(max)) + N'xxx");
    }

    [Test]
    [Arguments("geography")]
    [Arguments("hierarchyid")]
    [Arguments("sql_variant")]
    [Arguments("timestamp")]
    public async Task IsSupported_RejectsTypesWithoutALiteral_ThrowsOrReportsExpectedFailure(string type)
    {
        await Assert.That(SeedLiteral.IsSupported(type)).IsFalse();
    }
}
