using System.ComponentModel.DataAnnotations;

namespace Sentinel.Api;

internal static class RequestValidation
{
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
}
