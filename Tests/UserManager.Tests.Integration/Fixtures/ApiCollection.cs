namespace UserManager.Tests.Integration.Fixtures;

[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<UserAuthorizationFixture>
{
  public const string Name = "Blazor Server";
}
