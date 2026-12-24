using System.Reflection;
using MediatR;
using UserManagement.Application.Features.Users.Commands.Create;
using UserManagement.Domain.Entities;

namespace UserManagement.Tests.Integration.Architecture;

public sealed class ArchitectureTests(UserAuthorizationFixture fixture) : IClassFixture<UserAuthorizationFixture>
{
  [Fact]
  public void CompiledLayersDependOnlyOnTheirApprovedInnerLayers()
  {
    var domain = typeof(User).Assembly;
    var application = typeof(CreateUserCommand).Assembly;
    var infrastructure = typeof(FileDbOptions).Assembly;
    var web = typeof(WebApplicationMarker).Assembly;

    var allowed = new Dictionary<Assembly, string[]>
    {
      [domain] = [],
      [application] = [domain.GetName().Name!],
      [infrastructure] = [domain.GetName().Name!, application.GetName().Name!],
      [web] = [application.GetName().Name!, infrastructure.GetName().Name!]
    };

    foreach (var (assembly, dependencies) in allowed)
    {
      var repositoryReferences = assembly.GetReferencedAssemblies()
        .Select(reference => reference.Name!)
        .Where(name => name.StartsWith("UserManagement.", StringComparison.Ordinal));
      Assert.All(repositoryReferences, reference => Assert.Contains(reference, dependencies));
    }
  }

  [Fact]
  public void EveryUserUseCaseHasTheServerAuthorizationBehavior()
  {
    const string userFeature = "UserManagement.Application.Features.Users.";
    var requests = typeof(CreateUserCommand).Assembly.GetTypes()
      .Where(type => type.Namespace?.StartsWith(userFeature, StringComparison.Ordinal) == true && !type.IsAbstract)
      .Select(type => (Type: type, Request: type.GetInterfaces().SingleOrDefault(contract =>
        contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IRequest<>))))
      .Where(item => item.Request is not null).ToArray();
    Assert.NotEmpty(requests);

    var authorization = typeof(WebApplicationMarker).Assembly.GetType(
      "UserManagement.Web.Features.Authentication.UserManagementAuthorizationBehavior`2", throwOnError: true)!;
    using var scope = fixture.Factory.Services.CreateScope();
    foreach (var (request, contract) in requests)
    {
      var response = contract!.GetGenericArguments()[0];
      var behavior = typeof(IPipelineBehavior<,>).MakeGenericType(request, response);
      var instances = scope.ServiceProvider.GetServices(behavior);
      Assert.Contains(instances, item => item is not null && item.GetType().IsGenericType &&
        item.GetType().GetGenericTypeDefinition() == authorization);
    }
  }
}
