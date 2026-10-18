using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Api;

public sealed class ApiExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<ApiExceptionHandler> logger,
    IWebHostEnvironment environment) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (status, title) = exception switch
        {
            DomainAuthorizationException => (StatusCodes.Status403Forbidden, "Acesso negado"),
            DomainNotFoundException => (StatusCodes.Status404NotFound, "Recurso não encontrado"),
            DomainConflictException or DbUpdateException =>
                (StatusCodes.Status409Conflict, "Conflito de dados"),
            DomainValidationException =>
                (StatusCodes.Status400BadRequest, "Dados inválidos"),
            _ => (StatusCodes.Status500InternalServerError, "Erro interno"),
        };

        if (status == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Erro não tratado na API");
        }
        else
        {
            logger.LogWarning(
                "Requisição rejeitada com status {StatusCode}: {Message}",
                status,
                exception.Message);
        }

        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = new ProblemDetails
                {
                    Status = status,
                    Title = title,
                    Detail = status != StatusCodes.Status500InternalServerError
                        ? exception.Message
                        : environment.IsEnvironment("Testing")
                            ? $"{exception.GetType().Name}: {exception.Message}"
                            : "Não foi possível concluir a operação.",
                },
            });
    }
}
