using System.Reflection;
using Recruitment.Dal.Initialization;

namespace Recruitment.Tests.Unit;

public class ArchitectureAndScriptTests
{
    [Fact]
    public void Api_does_not_depend_on_Dal_directly()
    {
        // Компілятор додає посилання на збірку лише тоді, коли код її реально використовує.
        var referenced = typeof(Program).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToList();

        Assert.Contains("Recruitment.Bll", referenced);
        Assert.DoesNotContain("Recruitment.Dal", referenced);
        Assert.DoesNotContain("Microsoft.Data.SqlClient", referenced);
        Assert.DoesNotContain("Dapper", referenced);
    }

    [Fact]
    public void Bll_does_not_use_SqlClient_or_Dapper()
    {
        var referenced = typeof(Recruitment.Bll.DependencyInjection).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name).ToList();

        Assert.DoesNotContain("Microsoft.Data.SqlClient", referenced);
        Assert.DoesNotContain("Dapper", referenced);
    }

    [Fact]
    public void Script_is_split_on_GO_lines_only()
    {
        const string script = "USE HiringDb;\r\nGO\r\nSELECT 'GOAL' AS x; -- GO in text\n  go  \nPRINT 1;\nGO";

        var batches = DatabaseInitializer.SplitBatches(script);

        Assert.Equal(3, batches.Count);
        Assert.Contains("GOAL", batches[1]);
    }

    [Theory]
    [InlineData("schema.sql")]
    [InlineData("procedures.sql")]
    [InlineData("seed.sql")]
    public void Lab01_scripts_are_copied_to_output(string script) =>
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "Scripts", script)));
}
