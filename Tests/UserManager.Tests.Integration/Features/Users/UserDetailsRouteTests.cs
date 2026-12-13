using System.Diagnostics;
using MediatR;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Telerik.Blazor.Components;
using UserManagement.Application.Common;
using UserManagement.Application.Features.Users.Queries.GetById;
using UserManagement.Web.Components.Pages.Users;

namespace UserManager.Tests.Integration.Features.Users;

public sealed class UserDetailsRouteTests(UserAuthorizationFixture fixture) : IClassFixture<UserAuthorizationFixture>
{
  [Fact]
  public async Task ChangingTheRouteParameterOnTheSameComponent_RendersTheNewProfile()
  {
    await using var scope = fixture.Factory.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    var firstId = Guid.NewGuid();
    var nextId = Guid.NewGuid();
    const string firstName = "route-first";
    const string nextName = "route-target";
    var profiles = new Dictionary<Guid, string> { [firstId] = firstName, [nextId] = nextName };
    using var queryServices = new ServiceCollection()
      .AddLogging()
      .AddMediatR(options => options.RegisterServicesFromAssembly(typeof(GetUserByIdQuery).Assembly))
      .AddSingleton<IRequestHandler<GetUserByIdQuery, Result<GetUserByIdResponse>>>(new ProfileQuery(profiles))
      .BuildServiceProvider();
    var rendererServices = new RenderServices(services, queryServices.GetRequiredService<IMediator>());
    await using var renderer = new HtmlRenderer(rendererServices, services.GetRequiredService<ILoggerFactory>());
    var route = new DetailRoute(firstId);
    var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(DetailHost.Route)] = route });
    var root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<DetailHost>(parameters));
    var first = await renderer.Dispatcher.InvokeAsync(root.ToHtmlString);
    Assert.Contains(firstName, first, StringComparison.Ordinal);
    Assert.DoesNotContain(nextName, first, StringComparison.Ordinal);

    await route.NavigateAsync(nextId);
    var wait = Stopwatch.StartNew();
    string html;
    do
    {
      html = await renderer.Dispatcher.InvokeAsync(root.ToHtmlString);
      if (html.Contains(nextName, StringComparison.Ordinal))
      {
        break;
      }

      await Task.Delay(20);
    }
    while (wait.Elapsed < TimeSpan.FromSeconds(3));

    Assert.Contains(nextName, html, StringComparison.Ordinal);
    Assert.DoesNotContain(firstName, html, StringComparison.Ordinal);
  }

  private sealed class ProfileQuery(IReadOnlyDictionary<Guid, string> profiles)
    : IRequestHandler<GetUserByIdQuery, Result<GetUserByIdResponse>>
  {
    public Task<Result<GetUserByIdResponse>> Handle(GetUserByIdQuery request, CancellationToken ct)
    {
      var name = profiles[request.UserId];
      var profile = new GetUserByIdResponse(
        UserId: request.UserId, UserName: name, Email: $"{name}@example.test",
        FirstName: "Route", LastName: "Test", BirthDate: new DateOnly(1990, 1, 1),
        BirthPlace: "Szeged", City: "Szeged", FullName: "Route Test", ProfileVersion: "test-version");
      return Task.FromResult(Result<GetUserByIdResponse>.Ok(profile));
    }
  }

  private sealed class RenderServices(IServiceProvider services, IMediator mediator) : IServiceProvider
  {
    private readonly NavigationManager navigation = new TestNavigationManager();

    public object? GetService(Type serviceType)
    {
      if (serviceType == typeof(NavigationManager))
      {
        return navigation;
      }

      return serviceType == typeof(IMediator) ? mediator : services.GetService(serviceType);
    }
  }

  private sealed class TestNavigationManager : NavigationManager
  {
    public TestNavigationManager() => Initialize("https://localhost/", "https://localhost/");
  }

  private sealed class DetailRoute(Guid userId)
  {
    public Guid UserId { get; set; } = userId;
    public Func<Guid, Task> NavigateAsync { get; set; } = default!;
  }

  private sealed class DetailHost : ComponentBase
  {
    [Parameter] public DetailRoute Route { get; set; } = default!;

    protected override void OnInitialized() =>
      Route.NavigateAsync = id => InvokeAsync(() =>
      {
        Route.UserId = id;
        StateHasChanged();
      });

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
      builder.OpenComponent<TelerikRootComponent>(0);
      builder.AddComponentParameter(1, nameof(TelerikRootComponent.ChildContent), (RenderFragment)(child =>
      {
        child.OpenComponent<UserDetails>(0);
        child.AddComponentParameter(1, nameof(UserDetails.UserId), Route.UserId);
        child.CloseComponent();
      }));
      builder.CloseComponent();
    }
  }
}
