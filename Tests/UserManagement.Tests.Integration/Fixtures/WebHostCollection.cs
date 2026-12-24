namespace UserManagement.Tests.Integration.Fixtures;

[CollectionDefinition(Name)]
public class WebHostCollection : ICollectionFixture<UserAuthorizationFixture>
{
  public const string Name = "Blazor Server";
}
