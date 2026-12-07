using BuildingBlocks.Domain;
using Identity.Contracts.Members;
using Identity.Domain.Repositories;
using MediatR;

namespace Identity.Application.Features.Members.GetPublicMemberById;

public class GetPublicMemberByIdHandler : IRequestHandler<GetPublicMemberByIdQuery, Result<PublicMemberDto>>
{
    private readonly IUserRepository _userRepository;

    public GetPublicMemberByIdHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    public async Task<Result<PublicMemberDto>> Handle(
        GetPublicMemberByIdQuery request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            return Result.Failure<PublicMemberDto>("Membro não encontrado.");
        }

        return Result.Success(user.ToPublicMemberDto());
    }
}
