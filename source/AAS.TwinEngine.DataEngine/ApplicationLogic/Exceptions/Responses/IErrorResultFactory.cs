namespace AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Responses;

/// <summary>
/// Creates the IDTA <see cref="Result"/> payload for a failed request, so that exceptions and request
/// validation failures share one error contract.
/// </summary>
public interface IErrorResultFactory
{
    Result Create(HttpContext httpContext, int statusCode, string text);

    Result Create(HttpContext httpContext, int statusCode, IEnumerable<string> texts);
}
