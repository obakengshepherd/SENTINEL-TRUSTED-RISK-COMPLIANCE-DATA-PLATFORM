using System.ComponentModel.DataAnnotations;

namespace Sentinel.Api;

internal static class RequestValidation
{
    public const int DefaultPageLimit = 20;
    public const int MaximumPageLimit = 100;

    public static Dictionary<string, string[]> Validate(object? request)
    {
        if (request is null)
        {
            return new Dictionary<string, string[]>
            {
                ["request"] = ["A request body is required."]
            };
        }

        var validationResults = new List<ValidationResult>();
        Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            validationResults,
            validateAllProperties: true);

        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var validationResult in validationResults)
        {
            var propertyName = validationResult.MemberNames.FirstOrDefault();
            if (string.IsNullOrEmpty(propertyName))
            {
                propertyName = "request";
            }
            else
            {
                propertyName = char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
            }

            if (!errors.TryGetValue(propertyName, out var messages))
            {
                messages = [];
                errors.Add(propertyName, messages);
            }

            messages.Add(validationResult.ErrorMessage ?? "The value is invalid.");
        }

        return errors.ToDictionary(
            error => error.Key,
            error => error.Value.ToArray(),
            StringComparer.Ordinal);
    }

    public static void AddError(
        IDictionary<string, string[]> errors,
        string propertyName,
        string message)
    {
        var jsonPropertyName =
            char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
        var messages = errors.TryGetValue(jsonPropertyName, out var existing)
            ? existing.ToList()
            : [];
        messages.Add(message);
        errors[jsonPropertyName] = messages.ToArray();
    }

    public static Dictionary<string, string[]> ValidateRetrievalQuery(
        int? limit,
        int? offset,
        params (string Name, string? Value)[] textFilters)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (limit is < 1 or > MaximumPageLimit)
        {
            AddError(
                errors,
                nameof(limit),
                $"Limit must be between 1 and {MaximumPageLimit}.");
        }

        if (offset is < 0)
        {
            AddError(errors, nameof(offset), "Offset must be zero or greater.");
        }

        foreach (var (name, value) in textFilters)
        {
            if (value is not null && string.IsNullOrWhiteSpace(value))
            {
                AddError(errors, name, "Text filters must not be empty or whitespace.");
            }
        }

        return errors;
    }
}
