using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using MediatR;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using Telerik.Blazor.Components;
using UserManagement.Application.Common;
using UserManagement.Application.Features.Users.Queries.GetById;
using UserManagement.Web.Features.Users;

namespace UserManagement.Tests.Integration.Features.Users.Details;

public sealed class UserDetailsRouteTests(UserAuthorizationFixture fixture) : IClassFixture<UserAuthorizationFixture>
{
  [Fact]
  public async Task ChangingTheRouteParameterOnTheSameComponent_RendersTheNewProfile()
  {
    var firstId = Guid.NewGuid();
    var nextId = Guid.NewGuid();
    var firstBirthDate = new DateOnly(1990, 1, 1);
    var nextBirthDate = new DateOnly(1992, 2, 2);
    var profiles = new Dictionary<Guid, DateOnly> { [firstId] = firstBirthDate, [nextId] = nextBirthDate };
    using var queryServices = new ServiceCollection()
      .AddLogging()
      .AddMediatR(options => options.RegisterServicesFromAssembly(typeof(GetUserByIdQuery).Assembly))
      .AddSingleton<IRequestHandler<GetUserByIdQuery, Result<GetUserByIdResponse>>>(new ProfileQuery(profiles))
      .BuildServiceProvider();
    var mediator = queryServices.GetRequiredService<IMediator>();
    await using var renderHost = fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
    {
      services.AddSingleton(mediator);
      services.AddScoped<NavigationManager, TestNavigationManager>();
    }));
    await using var scope = renderHost.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
    var route = new DetailRoute(firstId);
    var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(DetailHost.Route)] = route });
    var root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<DetailHost>(parameters));
    var first = await renderer.Dispatcher.InvokeAsync(root.ToHtmlString);
    Assert.Equal(firstBirthDate, ReadBirthDate(first));

    await route.NavigateAsync(nextId);
    var wait = Stopwatch.StartNew();
    string html;
    do
    {
      html = await renderer.Dispatcher.InvokeAsync(root.ToHtmlString);
      if (ReadBirthDate(html) == nextBirthDate)
      {
        break;
      }

      await Task.Delay(20);
    }
    while (wait.Elapsed < TimeSpan.FromSeconds(3));

    Assert.Equal(nextBirthDate, ReadBirthDate(html));
  }

  private static DateOnly? ReadBirthDate(string html)
  {
    var input = Regex.Match(html, "<input\\b[^>]*\\bid=\"profile-birth-date\"[^>]*>");
    var value = Regex.Match(input.Value, "\\bvalue=\"([^\"]+)\"").Groups[1].Value;
    return DateOnly.TryParse(value, out var date) ||
      DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out date) ? date : null;
  }

  private sealed class ProfileQuery(IReadOnlyDictionary<Guid, DateOnly> profiles)
    : IRequestHandler<GetUserByIdQuery, Result<GetUserByIdResponse>>
  {
    public Task<Result<GetUserByIdResponse>> Handle(GetUserByIdQuery request, CancellationToken ct)
    {
      var profile = new GetUserByIdResponse(
        UserId: request.UserId, UserName: "route-test", Email: "route-test@example.test",
        FirstName: "Route", LastName: "Test", BirthDate: profiles[request.UserId],
        BirthPlace: "Szeged", City: "Szeged", FullName: "Route Test", ProfileVersion: "test-version");
      return Task.FromResult(Result<GetUserByIdResponse>.Ok(profile));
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
