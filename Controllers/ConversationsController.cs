using ARTISTO.Extensions;
using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ARTISTO.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class ConversationsController(
    IConversationQueries queries,
    IConversationStarter starter,
    IMessageSender sender) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<List<ConversationSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<List<ConversationSummaryResponse>>> GetConversations()
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized(new ApiErrorResponse("A valid user account is required to access conversations."));
        }

        var result = await queries.GetUserConversationsAsync(userId);

        return this.ToActionResult(result);
    }

    [HttpPost]
    [ProducesResponseType<ConversationDetailsResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConversationDetailsResponse>> StartOrGetConversation(StartConversationRequest request)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized(new ApiErrorResponse("A valid user account is required to start a conversation."));
        }

        var result = await starter.StartOrGetConversationAsync(request, userId);

        return this.ToActionResult(
            result,
            conversation => CreatedAtAction(nameof(GetById), new { id = conversation.Id }, conversation));
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType<ConversationDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConversationDetailsResponse>> GetById(int id)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized(new ApiErrorResponse("A valid user account is required to access conversations."));
        }

        var result = await queries.GetConversationByIdAsync(id, userId);

        return this.ToActionResult(result);
    }

    [HttpGet("{id:int}/messages")]
    [ProducesResponseType<IReadOnlyList<ChatMessageResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ChatMessageResponse>>> GetMessages(int id)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized(new ApiErrorResponse("A valid user account is required to access messages."));
        }

        var result = await queries.GetMessagesAsync(id, userId);

        return this.ToActionResult(result);
    }

    [HttpPost("{id:int}/messages")]
    [ProducesResponseType<ChatMessageResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatMessageResponse>> SendMessage(int id, SendMessageRequest request)
    {
        if (!User.TryGetUserId(out var userId))
        {
            return Unauthorized(new ApiErrorResponse("A valid user account is required to send a message."));
        }

        var result = await sender.SendMessageAsync(id, request, userId);

        return this.ToActionResult(
            result,
            message => StatusCode(StatusCodes.Status201Created, message));
    }
}
