using BuildingBlocks.Domain;
using Identity.Application.Common.Interfaces;
using Identity.Contracts.Auth;
using Identity.Domain.Entities;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Auth.UpdateTwitchChannel;

public class UpdateTwitchChannelHandler : IRequestHandler<UpdateTwitchChannelCommand, Result<TwitchLinkStatusDto>>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;

    public UpdateTwitchChannelHandler(
        IUserRepository userRepository,
        ICurrentUserService currentUserService)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
    }

    public async Task<Result<TwitchLinkStatusDto>> Handle(UpdateTwitchChannelCommand request, CancellationToken ct)
    {
        if (!_currentUserService.UserId.HasValue)
        {
            return Result<TwitchLinkStatusDto>.Failure("Usuário não autenticado.");
        }

        var user = await _userRepository.GetByIdAsync(_currentUserService.UserId.Value, ct);
        if (user is null)
        {
            return Result<TwitchLinkStatusDto>.Failure("Usuário não encontrado.");
        }

        string? normalizedLogin;
        try
        {
            normalizedLogin = User.NormalizeTwitchLogin(request.Channel);
        }
        catch (DomainException ex)
        {
            return Result<TwitchLinkStatusDto>.Failure(ex.Message);
        }

        if (!string.IsNullOrWhiteSpace(normalizedLogin))
        {
            var existingOwner = await _userRepository.GetByTwitchLoginAsync(normalizedLogin, ct);
            if (existingOwner is not null && existingOwner.Id != user.Id)
            {
                return Result<TwitchLinkStatusDto>.Failure("Este canal da Twitch já está vinculado a outro membro da plataforma.");
            }
        }

        user.UpdateTwitchChannel(normalizedLogin, request.ShowInTsurusLive);
        try
        {
            await _userRepository.UpdateAsync(user, ct);
        }
        catch (DomainException ex)
        {
            return Result<TwitchLinkStatusDto>.Failure(ex.Message);
        }

        return Result<TwitchLinkStatusDto>.Success(user.ToTwitchLinkStatusDto());
    }
}
