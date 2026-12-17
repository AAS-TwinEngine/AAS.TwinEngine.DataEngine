using System.Net.Mime;

using AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Responses;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace AAS.TwinEngine.DataEngine.ServiceConfiguration;

/// <summary>
/// Returns request binding and validation failures (e.g. <c>limit=abc</c>, an unknown <c>level</c> value or a
/// <c>limit</c> outside its range) as IDTA <see cref="Result"/> instead of ASP.NET Core's <c>ValidationProblemDetails</c>.
/// </summary>
public static class InvalidModelStateResponseExtensions
{
    public static IMvcBuilder AddIdtaInvalidModelStateResponse(this IMvcBuilder builder)
        => builder.ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = CreateResponse);

    public static IActionResult CreateResponse(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var httpContext = context.HttpContext;
        var texts = context.ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .SelectMany(entry => entry.Value!.Errors.Select(error => FormatError(entry.Key, error)))
            .ToList();

        var logger = httpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(InvalidModelStateResponseExtensions));
        logger.LogWarning("Request validation failed: {ValidationErrors}", texts);

        var result = httpContext.RequestServices.GetRequiredService<IErrorResultFactory>()
                                .Create(httpContext, StatusCodes.Status400BadRequest, texts);

        return new BadRequestObjectResult(result) { ContentTypes = { MediaTypeNames.Application.Json } };
    }

    // Exception details of binding failures are internal, so only the affected parameter is reported for them.
    private static string FormatError(string parameter, ModelError error)
    {
        var text = string.IsNullOrWhiteSpace(error.ErrorMessage) ? "The value is invalid." : error.ErrorMessage;
        return string.IsNullOrEmpty(parameter) ? text : $"{parameter}: {text}";
    }
}
