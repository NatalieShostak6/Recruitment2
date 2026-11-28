using System.Reflection;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using TalentProfiles.Application.Common.Messaging;
using TalentProfiles.Domain.Common;
using TalentProfiles.Infrastructure.Persistence;
using TalentProfiles.WebApi.Controllers;

namespace TalentProfiles.Tests.Unit;

/// <summary>
/// Правило залежностей Clean Architecture, перевірене на скомпільованих збірках: внутрішні шари не знають про
/// зовнішні, Application і контролери не бачать MongoDB.Driver, кожна операція — команда або запит MediatR.
/// </summary>
public class ArchitectureTests
{
    private static readonly Assembly Domain = typeof(BaseEntity).Assembly;
    private static readonly Assembly Application = typeof(ICommand).Assembly;
    private static readonly Assembly Infrastructure = typeof(MongoDbContext).Assembly;
    private static readonly Assembly WebApi = typeof(ApiControllerBase).Assembly;

    private static string[] References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    [Fact]
    public void Domain_references_no_other_layer_and_only_the_bson_types_of_mongodb()
    {
        var references = References(Domain);

        Assert.DoesNotContain(references, r => r.StartsWith("TalentProfiles.", StringComparison.Ordinal));
        Assert.DoesNotContain("MongoDB.Driver", references);
        Assert.Equal(["MongoDB.Bson"], references.Where(r => r.StartsWith("MongoDB", StringComparison.Ordinal)));
    }

    [Fact]
    public void Application_depends_only_on_Domain()
    {
        var references = References(Application);

        Assert.Equal(["TalentProfiles.Domain"], references.Where(r => r.StartsWith("TalentProfiles.", StringComparison.Ordinal)));
        Assert.DoesNotContain(references, r => r.StartsWith("MongoDB.Driver", StringComparison.Ordinal)
                                               || r.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Infrastructure_does_not_know_about_the_web_layer() =>
        Assert.DoesNotContain("TalentProfiles.WebApi", References(Infrastructure));

    [Fact]
    public void Controllers_talk_only_to_MediatR_never_to_MongoDB_or_repositories()
    {
        var controllers = WebApi.GetTypes().Where(t => t.IsSubclassOf(typeof(ControllerBase)) && !t.IsAbstract).ToList();
        Assert.Equal(2, controllers.Count);

        foreach (var controller in controllers)
        {
            var dependencies = controller.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
                .Concat(controller.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Select(f => f.FieldType));

            Assert.All(dependencies, type => Assert.False(
                type.Namespace?.StartsWith("MongoDB", StringComparison.Ordinal) == true
                || type.Namespace?.StartsWith("TalentProfiles.Infrastructure", StringComparison.Ordinal) == true
                || type.Namespace == "TalentProfiles.Domain.Interfaces",
                $"{controller.Name} depends on {type}"));
        }
    }

    [Fact]
    public void Every_request_is_a_command_or_a_query_with_exactly_one_handler()
    {
        var requests = Application.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetInterfaces().Any(IsRequest))
            .ToList();
        var handlers = Application.GetTypes()
            .SelectMany(t => t.GetInterfaces().Where(i => i.IsGenericType && IsHandler(i.GetGenericTypeDefinition())))
            .Select(i => i.GetGenericArguments()[0])
            .ToList();

        Assert.Equal(15, requests.Count); // 9 команд + 6 запитів
        Assert.All(requests, request =>
        {
            Assert.True(request.GetInterfaces().Any(i => i == typeof(ICommand) || IsGeneric(i, typeof(ICommand<>)) || IsGeneric(i, typeof(IQuery<>))),
                $"{request.Name} is neither ICommand nor IQuery");
            Assert.Single(handlers, h => h == request);
        });
    }

    [Fact]
    public void Every_command_and_parameterized_query_has_a_validator()
    {
        var validated = Application.GetTypes()
            .Select(t => t.BaseType)
            .Where(b => b is { IsGenericType: true } && b.GetGenericTypeDefinition() == typeof(FluentValidation.AbstractValidator<>))
            .Select(b => b!.GetGenericArguments()[0])
            .ToHashSet();

        var requests = Application.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetInterfaces().Any(IsRequest))
            .Where(t => t.GetProperties().Length > 0); // запит без параметрів (статистика) валідувати нічого

        Assert.All(requests, r => Assert.True(validated.Contains(r), $"{r.Name} has no validator"));
    }

    [Fact]
    public void Handlers_and_repositories_are_internal_details_of_their_layer()
    {
        // Обробники отримують лише абстракції Domain/Application (жодного MongoDbContext чи IMongoCollection).
        var handlerDependencies = Application.GetTypes()
            .Where(t => t.GetInterfaces().Any(i => i.IsGenericType && IsHandler(i.GetGenericTypeDefinition())))
            .SelectMany(t => t.GetConstructors().SelectMany(c => c.GetParameters()))
            .Select(p => p.ParameterType);

        Assert.All(handlerDependencies, type => Assert.True(type.IsInterface, $"Handler depends on concrete {type}"));
    }

    private static bool IsRequest(Type i) => i == typeof(IRequest) || IsGeneric(i, typeof(IRequest<>));

    private static bool IsHandler(Type definition) =>
        definition == typeof(IRequestHandler<,>) || definition == typeof(IRequestHandler<>);

    private static bool IsGeneric(Type type, Type definition) => type.IsGenericType && type.GetGenericTypeDefinition() == definition;
}
