using DbScaffolder.Model;

namespace DbScaffolder.Tests.Model;

[Category("Unit")]
public sealed class ObjectNameTests
{
    [Test]
    [Arguments("GL.Journal", "GL", "Journal")]
    [Arguments("[GL].[Journal]", "GL", "Journal")]
    [Arguments(" [Core].SystemUser ", "Core", "SystemUser")]
    [Arguments("[GL].[Odd.Name]", "GL", "Odd.Name")]
    [Arguments("[GL].[Odd]]Name]", "GL", "Odd]Name")]
    public async Task TryParse_AcceptsSchemaQualifiedNames_ReturnsExpectedResult(string value, string schema, string name)
    {
        var parsed = ObjectName.TryParse(value, out var result);

        await Assert.That(parsed).IsTrue();
        await Assert.That(result).IsEqualTo(new ObjectName(schema, name));
    }

    [Test]
    [Arguments("Journal")]
    [Arguments("db.GL.Journal")]
    [Arguments("[GL].[Journal")]
    [Arguments("GL.")]
    [Arguments("")]
    public async Task TryParse_RejectsNamesWithoutExactlySchemaAndObject_ThrowsOrReportsExpectedFailure(string value)
    {
        await Assert.That(ObjectName.TryParse(value, out _)).IsFalse();
    }

    [Test]
    public async Task Quoted_EscapesClosingBrackets_PreservesExpectedState()
    {
        await Assert.That(new ObjectName("GL", "Odd]Name").Quoted).IsEqualTo("[GL].[Odd]]Name]");
    }

    [Test]
    public async Task Comparer_IgnoresCase_PreservesExpectedState()
    {
        var equal = ObjectName.Comparer.Equals(new ObjectName("GL", "Journal"), new ObjectName("gl", "JOURNAL"));

        await Assert.That(equal).IsTrue();
    }
}
