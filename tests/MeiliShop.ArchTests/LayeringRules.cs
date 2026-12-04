using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using MeiliShop.Application.Products;
using MeiliShop.Domain.Products;
using MeiliShop.Infrastructure.Persistence;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace MeiliShop.ArchTests;

/// <summary>
/// 用可执行规则守住分层，而不是把「Api 不要直接引用 SDK」写在文档里等它腐化。
/// <para>
/// <b>必须以 Debug 产物运行</b>：ArchUnitNET 依赖 PDB 解析程序集依赖关系，
/// Release 下符号缺失会导致规则静默失真。CI 中请固定 <c>dotnet test -c Debug</c>。
/// </para>
/// </summary>
public sealed class LayeringRules
{
    private static readonly System.Reflection.Assembly DomainAssembly = typeof(Product).Assembly;
    private static readonly System.Reflection.Assembly ApplicationAssembly = typeof(SearchProductsHandler).Assembly;
    private static readonly System.Reflection.Assembly InfrastructureAssembly = typeof(MeiliShopDbContext).Assembly;
    private static readonly System.Reflection.Assembly ApiAssembly = typeof(MeiliShop.Api.Common.ApiResponses).Assembly;

    private static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies(DomainAssembly, ApplicationAssembly, InfrastructureAssembly, ApiAssembly)
        .Build();

    [Fact]
    public void Domain_Should_Not_Depend_On_Any_Other_Layer()
    {
        var rule = Types().That().ResideInAssembly(DomainAssembly).As("Domain")
            .Should().NotDependOnAny(
                Types().That().ResideInAssembly(ApplicationAssembly, InfrastructureAssembly, ApiAssembly).As("Upper layers"));

        rule.Check(Architecture);
    }

    [Fact]
    public void Application_Should_Not_Depend_On_Infrastructure_Or_Api()
    {
        var rule = Types().That().ResideInAssembly(ApplicationAssembly).As("Application")
            .Should().NotDependOnAny(
                Types().That().ResideInAssembly(InfrastructureAssembly, ApiAssembly).As("Outer layers"));

        rule.Check(Architecture);
    }

    [Fact]
    public void Application_Should_Not_Depend_On_Meilisearch_Sdk()
    {
        var rule = Types().That().ResideInAssembly(ApplicationAssembly).As("Application")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceMatching("^Meilisearch").As("Meilisearch SDK"));

        rule.Check(Architecture);
    }

    [Fact]
    public void Api_Should_Not_Depend_On_Meilisearch_Sdk()
    {
        // API 层只能通过 IProductSearchIndex 端口访问检索能力。
        // 一旦某人在端点里直接 new MeilisearchClient()，这条规则会立刻失败。
        var rule = Types().That().ResideInAssembly(ApiAssembly).As("Api")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceMatching("^Meilisearch").As("Meilisearch SDK"));

        rule.Check(Architecture);
    }

    [Fact]
    public void Api_Should_Not_Depend_On_EfCore()
    {
        // 端点不应该直接摸 DbContext：所有数据访问都必须走仓储端口。
        var rule = Types().That().ResideInAssembly(ApiAssembly).As("Api")
            .Should().NotDependOnAny(
                Types().That().ResideInNamespaceMatching("^Microsoft\\.EntityFrameworkCore").As("EF Core"));

        rule.Check(Architecture);
    }

    [Fact]
    public void Domain_Types_Should_Reside_In_Domain_Namespace()
    {
        var rule = Types().That().ResideInAssembly(DomainAssembly).As("Domain types")
            .Should().ResideInNamespaceMatching("^MeiliShop\\.Domain");

        rule.Check(Architecture);
    }
}
