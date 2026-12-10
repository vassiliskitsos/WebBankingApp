using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using WebBanking.Contracts.Common;

namespace WebBanking.Api.Controllers;

internal static class ControllerBaseExtensions
{
    // The user id comes only from the JWT, never from the request body.
    public static bool TryGetUserId(this ControllerBase controller, out int userId)
    {
        return int.TryParse(
            controller.User.FindFirstValue(ClaimTypes.NameIdentifier),
            out userId);
    }

    public static IActionResult ToCreatedResult<T>(
        this ControllerBase controller,
        Result<T> result)
    {
        return result.IsSuccess
            ? controller.StatusCode(StatusCodes.Status201Created, result.Value)
            : controller.ToErrorResult(result.Error!);
    }

    public static IActionResult ToOkResult<T>(
        this ControllerBase controller,
        Result<T> result)
    {
        return result.IsSuccess
            ? controller.Ok(result.Value)
            : controller.ToErrorResult(result.Error!);
    }

    public static IActionResult ToErrorResult(
        this ControllerBase controller,
        Error error)
    {
        return error.Type switch
        {
            ErrorType.Validation =>
                controller.BadRequest(new { error.Message }),

            ErrorType.Unauthorized =>
                controller.Unauthorized(new { error.Message }),

            ErrorType.NotFound =>
                controller.NotFound(new { error.Message }),

            ErrorType.Conflict =>
                controller.Conflict(new { error.Message }),

            ErrorType.Unprocessable =>
                controller.UnprocessableEntity(new { error.Message }),

            _ =>
                controller.StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new { Message = "An unexpected error occurred." })
        };
    }
}
