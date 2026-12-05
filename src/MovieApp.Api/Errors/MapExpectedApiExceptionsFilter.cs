using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MovieApp.Api.Errors;

/// <summary>
/// Turns expected application exceptions (not found, forbidden, conflict, validation...) into the same
/// problem details the global exception handler writes, but inside MVC. An exception that leaves the
/// controller passes the request-logging middleware first, which then records "responded 500" at error
/// level even though the client gets a 4xx. Mappings that log as errors are left to the global handler.
/// Registered for every controller in <see cref="DependencyInjection.AddApi"/>.
/// </summary>
internal sealed class MapExpectedApiExceptionsFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.ExceptionHandled
            || RequestAbortExceptionHandling.IsRequestAbortedCancellation(context.HttpContext, context.Exception)
            || !ApiExceptionMappings.TryMap(context.Exception, out var mapping)
            || mapping.LogAsError)
        {
            return;
        }

        context.Result = new ObjectResult(ApiProblemDetailsEnricher.Create(context.HttpContext, mapping))
        {
            StatusCode = mapping.Status,
            ContentTypes = { "application/problem+json" }
        };
        context.ExceptionHandled = true;
    }
}
