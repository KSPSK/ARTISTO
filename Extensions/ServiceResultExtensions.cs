using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.AspNetCore.Mvc;

namespace ARTISTO.Extensions;

public static class ServiceResultExtensions
{
    public static ActionResult ToActionResult<T>(
        this ControllerBase controller,
        ServiceResult<T> result,
        Func<T, ActionResult>? onSuccess = null)
    {
        return result.Status switch
        {
            ServiceStatus.Success => onSuccess is not null
                ? onSuccess(result.Value!)
                : controller.Ok(result.Value),
            ServiceStatus.Unauthorized => controller.Unauthorized(new ApiErrorResponse(result.ErrorMessage!)),
            ServiceStatus.NotFound => controller.NotFound(new ApiErrorResponse(result.ErrorMessage!)),
            ServiceStatus.Forbidden => result.ErrorMessage is null
                ? controller.Forbid()
                : controller.StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse(result.ErrorMessage)),
            ServiceStatus.BadRequest => controller.BadRequest(new ApiErrorResponse(result.ErrorMessage!)),
            ServiceStatus.Conflict => controller.Conflict(new ApiErrorResponse(result.ErrorMessage!)),
            _ => controller.StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
