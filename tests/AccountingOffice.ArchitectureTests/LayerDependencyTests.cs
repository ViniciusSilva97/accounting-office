using System.Reflection;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Infrastructure.Persistence;
using Xunit;

namespace AccountingOffice.ArchitectureTests;

public sealed class LayerDependencyTests
{
    [Fact]
    public void Domain_has_no_dependency_on_outer_layers_or_frameworks()
    {
        AssertDoesNotReference(
            typeof(Client).Assembly,
            "AccountingOffice.Application",
            "AccountingOffice.Infrastructure",
            "AccountingOffice.Api",
            "Microsoft.AspNetCore",
            "Microsoft.EntityFrameworkCore",
            "Npgsql");
    }

    [Fact]
    public void Application_depends_on_domain_but_not_on_implementation_layers()
    {
        var assembly = typeof(RegisterClientHandler).Assembly;

        AssertReferences(assembly, "AccountingOffice.Domain");
        AssertDoesNotReference(
            assembly,
            "AccountingOffice.Infrastructure",
            "AccountingOffice.Api",
            "Microsoft.AspNetCore",
            "Microsoft.EntityFrameworkCore",
            "Npgsql");
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_the_delivery_layer()
    {
        var assembly = typeof(AccountingOfficeDbContext).Assembly;

        AssertReferences(assembly, "AccountingOffice.Application", "AccountingOffice.Domain");
        AssertDoesNotReference(assembly, "AccountingOffice.Api");
    }

    [Fact]
    public void Api_is_the_composition_root_for_application_and_infrastructure()
    {
        AssertReferences(
            typeof(Program).Assembly,
            "AccountingOffice.Application",
            "AccountingOffice.Infrastructure");
    }

    [Fact]
    public void Message_read_http_adapters_do_not_depend_on_database_contexts()
    {
        var adapters = new[]
        {
            typeof(AccountingOffice.Api.Realtime.OfficeMessageReadService),
            typeof(AccountingOffice.Api.Realtime.PortalMessageReadService),
        };
        foreach (var adapter in adapters)
            Assert.DoesNotContain(adapter.GetConstructors().SelectMany(c => c.GetParameters()),
                parameter => typeof(Microsoft.EntityFrameworkCore.DbContext).IsAssignableFrom(parameter.ParameterType));
    }

    [Fact]
    public void Message_read_contracts_do_not_accept_http_identity_types()
    {
        var contracts = new[]
        {
            typeof(AccountingOffice.Application.Support.IOfficeMessageReadService),
            typeof(AccountingOffice.Application.Support.IPortalMessageReadService),
        };
        foreach (var contract in contracts)
            Assert.DoesNotContain(contract.GetMethods().SelectMany(m => m.GetParameters()),
                parameter => typeof(System.Security.Claims.ClaimsPrincipal).IsAssignableFrom(parameter.ParameterType));
    }

    private static void AssertReferences(Assembly assembly, params string[] expectedNames)
    {
        var references = assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToHashSet(StringComparer.Ordinal);
        var missing = expectedNames.Where(expected => !references.Contains(expected)).ToArray();

        Assert.Empty(missing);
    }

    private static void AssertDoesNotReference(Assembly assembly, params string[] forbiddenPrefixes)
    {
        var forbidden = assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(
                reference => forbiddenPrefixes.Any(
                    prefix => reference.StartsWith(prefix, StringComparison.Ordinal)))
            .ToArray();

        Assert.Empty(forbidden);
    }
}
