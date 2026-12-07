using BuildingBlocks.Domain;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TournamentCreator.WebApi.Middlewares;

public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ProblemDetails problemDetails;

        if (exception is ValidationException valEx)
        {
            _logger.LogWarning(exception, "Erro de validação interceptado pelo GlobalExceptionHandler.");
            var errors = valEx.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

            problemDetails = new ValidationProblemDetails(errors)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Erro de Validação de Entrada",
                Type = "https://tournaments.local/errors/validation",
                Detail = "Um ou mais campos enviados na requisição são inválidos.",
                Instance = httpContext.Request.Path
            };
        }
        else if (exception is DbUpdateConcurrencyException)
        {
            _logger.LogWarning(exception, "Conflito de concorrência interceptado pelo GlobalExceptionHandler.");
            problemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflito de Concorrência",
                Type = "https://tournaments.local/errors/concurrency",
                Detail = "Os dados foram alterados por outra ação simultânea. Por favor, recarregue a tela e tente novamente.",
                Instance = httpContext.Request.Path
            };
        }
        else if (IsUniqueConstraintViolation(exception))
        {
            _logger.LogWarning(exception, "Violação de unicidade interceptada pelo GlobalExceptionHandler.");
            problemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflito de Dados",
                Type = "https://tournaments.local/errors/conflict",
                Detail = "Já existe um registro com os mesmos dados únicos informados.",
                Instance = httpContext.Request.Path
            };
        }
        else if (exception.Message.Contains("Conflito de versão no Draft", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(exception, "Conflito de versão no Draft interceptado pelo GlobalExceptionHandler.");
            problemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflito de Concorrência no Draft",
                Type = "https://tournaments.local/errors/draft-concurrency",
                Detail = "O estado do Draft foi alterado por outra ação simultânea. A tela foi sincronizada com a versão mais recente.",
                Instance = httpContext.Request.Path
            };
        }
        else if (exception is ForbiddenDomainException forbiddenEx)
        {
            _logger.LogWarning(exception, "Acesso negado interceptado pelo GlobalExceptionHandler.");
            problemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Acesso Negado",
                Type = "https://tournaments.local/errors/forbidden",
                Detail = forbiddenEx.Message,
                Instance = httpContext.Request.Path
            };
        }
        else if (exception is BadHttpRequestException badHttpEx)
        {
            _logger.LogWarning(exception, "Requisição HTTP inválida interceptada pelo GlobalExceptionHandler.");
            var statusCode = badHttpEx.StatusCode == StatusCodes.Status413PayloadTooLarge
                ? StatusCodes.Status413PayloadTooLarge
                : StatusCodes.Status400BadRequest;

            problemDetails = new ProblemDetails
            {
                Status = statusCode,
                Title = statusCode == StatusCodes.Status413PayloadTooLarge
                    ? "Arquivo ou Payload Muito Grande"
                    : "Requisição Inválida",
                Type = statusCode == StatusCodes.Status413PayloadTooLarge
                    ? "https://tournaments.local/errors/payload-too-large"
                    : "https://tournaments.local/errors/bad-request",
                Detail = statusCode == StatusCodes.Status413PayloadTooLarge
                    ? "O arquivo ou conteúdo enviado excede o tamanho máximo permitido pelo servidor."
                    : "O corpo ou formato da requisição é inválido.",
                Instance = httpContext.Request.Path
            };
        }
        else if (exception is DomainException domainEx)
        {
            _logger.LogWarning(exception, "Regra de domínio violada interceptada pelo GlobalExceptionHandler.");
            problemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Regra de Torneio Violada",
                Type = "https://tournaments.local/errors/domain-rule",
                Detail = domainEx.Message,
                Instance = httpContext.Request.Path
            };
        }
        else
        {
            _logger.LogError(exception, "Erro inesperado interceptado pelo GlobalExceptionHandler.");
            problemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Erro Interno no Servidor",
                Type = "https://tournaments.local/errors/internal-server-error",
                Detail = "Ocorreu uma falha inesperada no processamento da solicitação.",
                Instance = httpContext.Request.Path
            };
        }

        httpContext.Response.StatusCode = problemDetails.Status ?? StatusCodes.Status500InternalServerError;
        httpContext.Response.ContentType = "application/problem+json";

        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }

    private static bool IsUniqueConstraintViolation(Exception exception)
    {
        if (exception is not DbUpdateException dbEx)
        {
            return false;
        }

        var innerMsg = dbEx.InnerException?.Message;
        return !string.IsNullOrWhiteSpace(innerMsg) &&
               (innerMsg.Contains("23505", StringComparison.Ordinal) ||
                innerMsg.Contains("duplicate key value violates unique constraint", StringComparison.OrdinalIgnoreCase) ||
                innerMsg.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase));
    }
}
