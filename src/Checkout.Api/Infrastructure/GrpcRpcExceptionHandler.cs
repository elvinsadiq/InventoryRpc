using Grpc.Core;
using Microsoft.AspNetCore.Diagnostics;

namespace Checkout.Api.Infrastructure;

public sealed class GrpcRpcExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;
    private readonly ILogger<GrpcRpcExceptionHandler> _logger;

    public GrpcRpcExceptionHandler(
        IProblemDetailsService problemDetailsService,
        ILogger<GrpcRpcExceptionHandler> logger)
    {
        ArgumentNullException.ThrowIfNull(problemDetailsService);
        ArgumentNullException.ThrowIfNull(logger);

        _problemDetailsService = problemDetailsService;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not RpcException rpcException)
        {
            return false;
        }

        var (statusCode, title) = rpcException.StatusCode switch
        {
            StatusCode.InvalidArgument => (StatusCodes.Status400BadRequest, "Invalid reservation request"),
            StatusCode.NotFound => (StatusCodes.Status404NotFound, "Resource not found"),
            StatusCode.AlreadyExists => (StatusCodes.Status409Conflict, "Idempotency key conflict"),
            StatusCode.FailedPrecondition => (StatusCodes.Status409Conflict, "Inventory precondition failed"),
            StatusCode.DeadlineExceeded => (StatusCodes.Status504GatewayTimeout, "Upstream inventory deadline exceeded"),
            StatusCode.Unavailable => (StatusCodes.Status503ServiceUnavailable, "Inventory service unavailable"),
            _ => (StatusCodes.Status502BadGateway, "Upstream inventory RPC failure")
        };

        _logger.LogWarning(
            rpcException,
            "Upstream gRPC failure {GrpcStatus} mapped to HTTP {StatusCode} for {Path}",
            rpcException.StatusCode,
            statusCode,
            httpContext.Request.Path);

        httpContext.Response.StatusCode = statusCode;

        var wroteProblem = await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = rpcException,
            ProblemDetails =
            {
                Status = statusCode,
                Title = title,
                Detail = rpcException.Status.Detail,
                Extensions =
                {
                    ["grpcStatus"] = rpcException.StatusCode.ToString()
                }
            }
        });

        if (!wroteProblem)
        {
            await Results.Problem(
                title: title,
                detail: rpcException.Status.Detail,
                statusCode: statusCode,
                extensions: new Dictionary<string, object?>
                {
                    ["grpcStatus"] = rpcException.StatusCode.ToString()
                }).ExecuteAsync(httpContext);
        }

        return true;
    }
}
