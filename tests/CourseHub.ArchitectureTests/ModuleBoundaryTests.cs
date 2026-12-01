using NetArchTest.Rules;
using Shouldly;

namespace CourseHub.ArchitectureTests;

/// <summary>Dependency rules from docs/Architecture.md §3.</summary>
public sealed class ModuleBoundaryTests
{
    [Fact]
    public void Shared_DoesNotDependOnAnyModule()
    {
        Modules.SolutionReferences(Modules.Shared).ShouldBeEmpty();
    }

    /// <summary>
    /// Phase 4A: Billing is built on its own, without any other module.
    /// Phase 4B removes this test when Billing starts using Courses and Enrollment contracts.
    /// </summary>
    [Fact]
    public void Billing_IsStandalone_Phase4A()
    {
        Modules.SolutionReferences(Modules.Main["Billing"])
            .Where(name => name.EndsWith(".Contracts", StringComparison.Ordinal) && name != "CourseHub.Billing.Contracts")
            .ShouldBeEmpty("in Phase 4A Billing must not know any other module");
    }

    [Fact]
    public void SharedInfrastructure_DependsOnlyOnShared()
    {
        Modules.SolutionReferences(Modules.SharedInfrastructure)
            .Where(name => name != Modules.Shared.GetName().Name)
            .ShouldBeEmpty("CourseHub.Shared.Infrastructure must not know any module");
    }

    [Theory]
    [MemberData(nameof(Modules.Names), MemberType = typeof(Modules))]
    public void Module_DependsOnlyOnSharedAndContracts(string module)
    {
        string[] allowedShared = [Modules.Shared.GetName().Name!, Modules.SharedInfrastructure.GetName().Name!];

        var forbidden = Modules.SolutionReferences(Modules.Main[module])
            .Where(name => !allowedShared.Contains(name) && !name.EndsWith(".Contracts", StringComparison.Ordinal));

        forbidden.ShouldBeEmpty($"module '{module}' must reach other modules only through their Contracts");
    }

    [Theory]
    [MemberData(nameof(Modules.Names), MemberType = typeof(Modules))]
    public void Contracts_DependOnlyOnShared(string module)
    {
        var forbidden = Modules.SolutionReferences(Modules.Contracts(module))
            .Where(name => name != Modules.Shared.GetName().Name);

        forbidden.ShouldBeEmpty($"'{module}.Contracts' may reference only CourseHub.Shared");
    }

    [Theory]
    [MemberData(nameof(Modules.Names), MemberType = typeof(Modules))]
    public void Contracts_DoNotUseEfCoreOrAspNetCore(string module)
    {
        var result = Types.InAssembly(Modules.Contracts(module))
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Theory]
    [MemberData(nameof(Modules.Names), MemberType = typeof(Modules))]
    public void Module_ExposesOnlyItsRegistrationClass(string module)
    {
        var result = Types.InAssembly(Modules.Main[module])
            .That()
            .DoNotHaveName($"{module}Module")
            .And()
            .DoNotResideInNamespaceEndingWith(".Infrastructure.Migrations") // EF Core generates public migration classes
            .ShouldNot()
            .BePublic()
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }
}
