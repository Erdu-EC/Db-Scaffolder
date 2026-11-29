using DbScaffolder.SqlServer;

namespace DbScaffolder.Tests.SqlServer;

[Category("Unit")]
public sealed class SqlTypeFormatterTests
{
    [Test]
    [Arguments("varchar", 100, 0, 0, "varchar(100)")]
    [Arguments("varchar", -1, 0, 0, "varchar(max)")]
    [Arguments("nvarchar", 200, 0, 0, "nvarchar(100)")]
    [Arguments("nvarchar", -1, 0, 0, "nvarchar(max)")]
    [Arguments("nchar", 20, 0, 0, "nchar(10)")]
    [Arguments("varbinary", -1, 0, 0, "varbinary(max)")]
    [Arguments("decimal", 9, 18, 2, "decimal(18, 2)")]
    [Arguments("numeric", 5, 9, 0, "numeric(9, 0)")]
    [Arguments("datetime2", 8, 27, 7, "datetime2(7)")]
    [Arguments("time", 5, 16, 3, "time(3)")]
    [Arguments("INT", 4, 10, 0, "int")]
    [Arguments("uniqueidentifier", 16, 0, 0, "uniqueidentifier")]
    public async Task Format_SystemTypes(string type, int maxLength, int precision, int scale, string expected)
    {
        var formatted = SqlTypeFormatter.Format(type, false, "sys", maxLength, precision, scale);

        await Assert.That(formatted).IsEqualTo(expected);
    }

    [Test]
    public async Task Format_UserDefinedTypeIsSchemaQualified_ReturnsExpectedResult()
    {
        var formatted = SqlTypeFormatter.Format("Phone", true, "App", 20, 0, 0);

        await Assert.That(formatted).IsEqualTo("[App].[Phone]");
    }
}
