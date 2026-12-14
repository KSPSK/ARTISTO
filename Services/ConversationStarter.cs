using ARTISTO.Data;
using ARTISTO.Models;
using Microsoft.EntityFrameworkCore;

namespace ARTISTO.Services;

public sealed class ConversationStarter(IChatRepository chat) : IConversationStarter
{
    public async Task<ServiceResult<ConversationDetailsResponse>> StartOrGetConversationAsync(StartConversationRequest request, int currentUserId)
    {
        var currentUser = await chat.GetUserByIdAsync(currentUserId);
        if (currentUser is null)
        {
            return ServiceResult<ConversationDetailsResponse>.Unauthorized("A valid user account is required to start a conversation.");
        }

        if (request.ParticipantId <= 0)
        {
            return ServiceResult<ConversationDetailsResponse>.BadRequest("A valid participant ID is required.");
        }

        if (request.ParticipantId == currentUserId)
        {
            return ServiceResult<ConversationDetailsResponse>.BadRequest("You cannot start a conversation with yourself.");
        }

        var initialMessage = request.InitialMessage?.Trim();
        if (initialMessage is not null)
        {
            if (initialMessage.Length == 0)
            {
                return ServiceResult<ConversationDetailsResponse>.BadRequest("Initial message cannot be blank.");
            }

            if (initialMessage.Length > 2000)
            {
                return ServiceResult<ConversationDetailsResponse>.BadRequest("Message content cannot exceed 2000 characters.");
            }
        }

        var targetUser = await chat.GetUserByIdAsync(request.ParticipantId);
        if (targetUser is null)
        {
            return ServiceResult<ConversationDetailsResponse>.NotFound($"User {request.ParticipantId} was not found.");
        }

        ArtworkListing? listing = null;
        if (request.ArtworkListingId.HasValue)
        {
            if (request.ArtworkListingId.Value <= 0)
            {
                return ServiceResult<ConversationDetailsResponse>.BadRequest("A valid artwork listing ID is required.");
            }

            listing = await chat.GetArtworkListingByIdAsync(request.ArtworkListingId.Value);
            if (listing is null)
            {
                return ServiceResult<ConversationDetailsResponse>.NotFound($"Artwork listing {request.ArtworkListingId.Value} was not found.");
            }

            if (listing.UserId is null)
            {
                return ServiceResult<ConversationDetailsResponse>.BadRequest("This artwork listing does not have an owner.");
            }

            if (listing.UserId != currentUserId && listing.UserId != request.ParticipantId)
            {
                return ServiceResult<ConversationDetailsResponse>.BadRequest("One of the conversation participants must be the owner of the artwork listing.");
            }
        }

        var userOneId = Math.Min(currentUserId, request.ParticipantId);
        var userTwoId = Math.Max(currentUserId, request.ParticipantId);

        var conversation = await chat.GetConversationByParticipantsAsync(userOneId, userTwoId, request.ArtworkListingId);
        var now = DateTime.UtcNow;

        if (conversation is null)
        {
            conversation = new Conversation
            {
                UserOneId = userOneId,
                UserOne = userOneId == currentUserId ? currentUser : targetUser,
                UserTwoId = userTwoId,
                UserTwo = userTwoId == currentUserId ? currentUser : targetUser,
                ArtworkListingId = request.ArtworkListingId,
                ArtworkListing = listing,
                CreatedAtUtc = now,
                LastMessageAtUtc = now
            };

            if (initialMessage is not null)
            {
                conversation.Messages.Add(new ChatMessage
                {
                    SenderId = currentUserId,
                    Sender = currentUser,
                    Content = initialMessage,
                    SentAtUtc = now
                });
            }

            await chat.AddConversationAsync(conversation);

            try
            {
                await chat.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                chat.ResetChangeTracker();
                conversation = await chat.GetConversationByParticipantsAsync(userOneId, userTwoId, request.ArtworkListingId);
                if (conversation is null)
                {
                    throw;
                }

                if (initialMessage is not null)
                {
                    var recoveredUser = await chat.GetUserByIdAsync(currentUserId);
                    await AppendMessageAsync(conversation, currentUserId, recoveredUser, initialMessage, now);
                }
            }
        }
        else if (initialMessage is not null)
        {
            await AppendMessageAsync(conversation, currentUserId, currentUser, initialMessage, now);
        }

        return ServiceResult<ConversationDetailsResponse>.Success(ChatResponseMapper.ToDetailsResponse(conversation, currentUserId));
    }

    private async Task AppendMessageAsync(
        Conversation conversation, int senderId, User? sender, string content, DateTime sentAtUtc)
    {
        var message = new ChatMessage
        {
            ConversationId = conversation.Id,
            Conversation = conversation,
            SenderId = senderId,
            Sender = sender,
            Content = content,
            SentAtUtc = sentAtUtc
        };

        conversation.LastMessageAtUtc = sentAtUtc;
        conversation.Messages.Add(message);
        await chat.AddMessageAsync(message);
        await chat.SaveChangesAsync();
    }
}
