using System.Reflection;
using ThixCalendar.CloudModule;
using ThixCalendar.Web;

namespace ThixCalendar.Module.Tests;

/// <summary>
/// The rules of the layers (MatDesign docs/PRODUCT-MODULES.md section 1a), as tests: the product knows nothing of MatCloud, the adapter only the
/// contract, and neither knows the desktop app.
/// </summary>
public sealed class RuleTests
{
    private static readonly Assembly Product = typeof(CalendarWeb).Assembly;
    private static readonly Assembly Adapter = typeof(CalendarModule).Assembly;

    [Fact]
    public void The_product_references_no_assembly_of_MatCloud_not_even_the_contract()
    {
        var names = Product.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        Assert.DoesNotContain(names, n => n.StartsWith("MatCloud", StringComparison.Ordinal));
        Assert.DoesNotContain("ThixCalendar.CloudModule", names);
        Assert.DoesNotContain("ThixCalendar.Core", names);
        Assert.Contains("ThixCalendar.Domain", names); // the domain as a project (rule 5), never a copy
    }

    [Fact]
    public void The_adapter_references_of_MatCloud_only_the_contract()
    {
        var names = Adapter.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        Assert.Equal(["MatCloud.Modules"], names.Where(n => n.StartsWith("MatCloud", StringComparison.Ordinal)));
        Assert.Contains("ThixCalendar.Web", names);
        Assert.DoesNotContain("ThixCalendar.Core", names);
    }

    [Fact]
    public void No_type_of_the_product_lives_in_a_namespace_of_MatCloud_and_its_sources_use_none()
    {
        Assert.DoesNotContain(Product.GetTypes(), t => t.Namespace?.StartsWith("MatCloud", StringComparison.Ordinal) == true);
        var folder = Path.Combine(Root(), "src", "ThixCalendar.Web");
        var offenders = Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".cshtml", StringComparison.Ordinal)) && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .Where(f => File.ReadAllLines(f).Any(l => l.TrimStart().StartsWith("using MatCloud", StringComparison.Ordinal) || l.TrimStart().StartsWith("@using MatCloud", StringComparison.Ordinal)))
            .ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void The_business_layer_never_sees_the_request()
    {
        var business = Product.GetTypes().Where(t => t.Namespace is "ThixCalendar.Web.Business" or "ThixCalendar.Web.Data");
        var offenders = business
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetParameters().Any(p => p.ParameterType.FullName == "Microsoft.AspNetCore.Http.HttpContext"))
                .Select(m => $"{t.Name}.{m.Name}"))
            .ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void The_adapter_is_built_for_major_1_of_the_contract()
    {
        var contract = Adapter.GetReferencedAssemblies().Single(a => a.Name == MatCloud.Modules.ModuleSdk.AssemblyName);
        Assert.Equal(MatCloud.Modules.ModuleSdk.Major, contract.Version!.Major);
    }

    [Fact]
    public void Its_own_tables_and_their_history_are_in_its_own_schema()
    {
        using var db = new ThixCalendar.Web.Data.CalendarDbDesignFactory().CreateDbContext([]);
        Assert.Equal("calendar", Microsoft.EntityFrameworkCore.RelationalModelExtensions.GetDefaultSchema(db.Model));
        var relational = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptions>(db)
            .Extensions.OfType<Microsoft.EntityFrameworkCore.Infrastructure.RelationalOptionsExtension>().Single();
        Assert.Equal("calendar", relational.MigrationsHistoryTableSchema);
    }

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "module.props")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("module.props not found.");
    }
}
