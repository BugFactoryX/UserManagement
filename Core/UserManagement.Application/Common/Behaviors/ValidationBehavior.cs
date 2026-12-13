namespace UserManagement.Application.Common.Behaviors;

using FluentValidation.Results;

public sealed class ValidationBehavior<TRequest, TResponse>(
  IEnumerable<IValidator<TRequest>> validators)
  : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
  public async Task<TResponse> Handle(
    TRequest request,
    RequestHandlerDelegate<TResponse> next,
    CancellationToken ct)
  {
    List<ValidationFailure>? errors = null;
    foreach (var validator in validators)
    {
      ct.ThrowIfCancellationRequested();
      var result = await validator.ValidateAsync(new ValidationContext<TRequest>(request), ct);
      if (result.Errors.Count > 0)
      {
        errors ??= [];
        errors.AddRange(result.Errors);
      }
    }

    if (errors is null)
      return await next(ct);

    var failures = errors
      .Where(f => f is not null)
      .GroupBy(f => f.PropertyName)
      .ToDictionary(
        g => g.Key,
        g => g.Select(f => f.ErrorMessage).Distinct().ToArray()
      );

    if (failures.Count == 0)
      return await next(ct);

    return CreateValidationResponse<TResponse>(failures);
  }

  private static T CreateValidationResponse<T>(Dictionary<string, string[]> failures)
  {
    var t = typeof(T);

    if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Result<>))
    {
      var valueType = t.GetGenericArguments()[0];
      var method = typeof(Result<>).MakeGenericType(valueType).GetMethod(nameof(Result<int>.Validation));
      return (T)method!.Invoke(null, [failures])!;
    }

    throw new InvalidOperationException($"ValidationBehavior cannot create response for {typeof(T).Name}");
  }
}
