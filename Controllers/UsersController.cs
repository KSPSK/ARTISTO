using ARTISTO.Extensions;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ARTISTO.Controllers;

[ApiController]
[Route("api/[controller]")]
public class UsersController : ControllerBase
{
    private readonly IUserService _userService;
    private readonly ISocialService _social;
    private int? Viewer => User.Identity?.IsAuthenticated == true && User.TryGetUserId(out var id) ? id : null;

    public UsersController(IUserService userService, ISocialService social)
    {
        _userService = userService;
        _social = social;
    }

    [HttpPost("register")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<UserResponse>> Register(UserRegisterRequest request)
    {
        var result = await _userService.RegisterAsync(request);
        if (!result.IsSuccess)
        {
            return BadRequest(new ApiErrorResponse(result.ErrorMessage!));
        }

        var user = result.Value!;
        await SignInUser(user);

        return CreatedAtAction(
            nameof(GetById),
            new { id = user.Id },
            (await _social.UsersAsync(new[] { UserService.ToResponse(user) }, user.Id)).Single());
    }

    [HttpPost("login")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserResponse>> Login(UserLoginRequest request)
    {
        var result = await _userService.AuthenticateAsync(request);
        if (!result.IsSuccess)
        {
            return Unauthorized(new ApiErrorResponse(result.ErrorMessage!));
        }

        var user = result.Value!;
        await SignInUser(user);

        return Ok((await _social.UsersAsync(new[] { UserService.ToResponse(user) }, user.Id)).Single());
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserResponse>> GetCurrentUser()
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized(new ApiErrorResponse("The authentication session is invalid."));
        }

        var user = await _userService.GetByIdAsync(userId);
        if (user is null)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Unauthorized(new ApiErrorResponse("The authenticated user no longer exists."));
        }

        return Ok((await _social.UsersAsync(new[] { user }, Viewer)).SingleOrDefault());
    }

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<UserResponse>>> GetAll()
    {
        var users = await _userService.GetAllAsync();
        return Ok(await _social.UsersAsync(users, Viewer));
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserResponse>> GetById(int id)
    {
        var user = await _userService.GetByIdAsync(id);
        if (user is null)
        {
            return NotFound(new ApiErrorResponse($"User {id} was not found."));
        }

        return Ok((await _social.UsersAsync(new[] { user }, Viewer)).SingleOrDefault());
    }

    [HttpGet("{id:int}/artworklistings")]
    [ProducesResponseType<IEnumerable<ArtworkResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IEnumerable<ArtworkResponse>>> GetListings(int id)
    {
        var result = await _userService.GetListingsAsync(id);
        if (!result.IsSuccess)
        {
            return NotFound(new ApiErrorResponse(result.ErrorMessage!));
        }

        return Ok(await _social.ArtworksAsync(result.Value!, Viewer));
    }

    [Authorize]
    [HttpPut("{id:int}")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserResponse>> Update(int id, UserUpdateRequest request)
    {
        if (!User.TryGetUserId(out var currentUserId))
        {
            return Unauthorized(new ApiErrorResponse("The authentication session is invalid."));
        }

        var result = await _userService.UpdateAsync(id, request, currentUserId);

        return result.Status switch
        {
            ServiceStatus.Success => Ok((await _social.UsersAsync(new[] { result.Value! }, Viewer)).SingleOrDefault()),
            ServiceStatus.NotFound => NotFound(new ApiErrorResponse(result.ErrorMessage!)),
            ServiceStatus.Forbidden => Forbid(),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    private async Task SignInUser(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new("session_version", user.SessionVersion.ToString())
        };

        if (user.IsAdmin)
        {
            claims.Add(new Claim(ClaimTypes.Role, "Admin"));
        }

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = false });
    }
}
