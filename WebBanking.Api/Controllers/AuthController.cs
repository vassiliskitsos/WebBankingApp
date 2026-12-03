using Microsoft.AspNetCore.Mvc;
using WebBanking.Api.Services.Interfaces;
using WebBanking.Contracts.Auth;
using WebBanking.Contracts.Common;

namespace WebBanking.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    IRegistrationService registrationService,
    ILoginService loginService) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register(
        [FromBody] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var result = await registrationService.RegisterAsync(
            request,
            cancellationToken);

        if (result.IsSuccess)
        {
            return StatusCode(
                StatusCodes.Status201Created,
                new { userId = result.Value });
        }

        var error = result.Error!;

        return error.Type switch
        {
            ErrorType.Validation =>
                BadRequest(new { message = error.Message }),

            ErrorType.Conflict =>
                Conflict(new { message = error.Message }),

            _ =>
                StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new { message = "An unexpected error occurred." })
        };
    }

    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await loginService.LoginAsync(
            request,
            cancellationToken);

        if (result.IsSuccess)
        {
            return Ok(result.Value);
        }

        var error = result.Error!;

        return error.Type switch
        {
            ErrorType.Unauthorized =>
                Unauthorized(new { error.Message }),

            ErrorType.Validation =>
                BadRequest(new { error.Message }),

            _ =>
                StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new { Message = "An unexpected error occurred." })
        };
    }
}
