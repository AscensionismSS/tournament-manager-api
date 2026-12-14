using System.Text.RegularExpressions;
using BuildingBlocks.Domain;
using Identity.Domain.Enums;

namespace Identity.Domain.Entities;

public partial class User : AggregateRoot<Guid>
{
    public const int DisplayNameMinLength = 2;
    public const int DisplayNameMaxLength = 24;
    public const string DisplayNamePattern = @"^[a-zA-Z0-9._-]+$";

    public const int TwitchLoginMinLength = 3;
    public const int TwitchLoginMaxLength = 25;
    public const string TwitchLoginPattern = @"^[a-z0-9][a-z0-9_]{2,24}$";

    public const ulong SteamIdOffset = 76561197960265728UL;
    public const ulong SteamId64Base = 76561197960265728UL;
    public const ulong MaxSteamId64 = SteamId64Base + uint.MaxValue;

    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public UserRole Role { get; private set; }
    public ulong? SteamId { get; private set; }
    public bool IsSteamLocked { get; private set; }

    public int? DotaRankTier { get; private set; }
    public int? DotaLeaderboardRank { get; private set; }
    public string? DotaPersonaName { get; private set; }
    public string? DotaAvatarUrl { get; private set; }
    public DateTime? LastDotaSyncAtUtc { get; private set; }

    public string? TwitchLogin { get; private set; }
    public bool ShowInTsurusLive { get; private set; } = true;
    public DateTime? TwitchLastLiveAtUtc { get; private set; }

    private readonly List<DotaRole> _roles = [];
    public IReadOnlyCollection<DotaRole> Roles => _roles.AsReadOnly();
    public DotaRole? PreferredRole { get; private set; }

    public bool IsActive { get; private set; } = true;
    public bool IsTournamentEligible { get; private set; } = true;
    public string? StatusReason { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? LastLoginAtUtc { get; private set; }
    public DateTime? PasswordChangedAtUtc { get; private set; }
    public DateTime? TokensRevokedBeforeUtc { get; private set; }

    public UserPreferences Preferences { get; private set; } = UserPreferences.Default;

    protected User() { }

    public User(
        string email,
        string passwordHash,
        string displayName,
        UserRole role = UserRole.User)
    {
        if (string.IsNullOrWhiteSpace(email))
            throw new DomainException("O email do usuário é obrigatório.");

        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new DomainException("O hash de senha é obrigatório.");

        Id = Guid.NewGuid();
        Email = email.Trim().ToLowerInvariant();
        PasswordHash = passwordHash;
        DisplayName = ValidateDisplayName(displayName);
        Role = role;
        IsSteamLocked = false;
        CreatedAtUtc = DateTime.UtcNow;
    }

    public void RecordLogin()
    {
        LastLoginAtUtc = DateTime.UtcNow;
    }

    public void UpdatePassword(string newPasswordHash, bool revokeExistingSessions = true)
    {
        if (string.IsNullOrWhiteSpace(newPasswordHash))
            throw new DomainException("O novo hash de senha é obrigatório.");

        PasswordHash = newPasswordHash;
        if (revokeExistingSessions)
        {
            PasswordChangedAtUtc = DateTime.UtcNow;
        }
    }

    public void RevokeAllSessions(DateTime? utcNow = null)
    {
        TokensRevokedBeforeUtc = utcNow ?? DateTime.UtcNow;
    }

    public void UpdateDisplayName(string newDisplayName)
    {
        DisplayName = ValidateDisplayName(newDisplayName);
    }

    private static string ValidateDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            throw new DomainException("O nome de exibição é obrigatório.");

        var trimmed = displayName.Trim();
        if (trimmed.Length < DisplayNameMinLength || trimmed.Length > DisplayNameMaxLength)
            throw new DomainException($"O nick da plataforma deve ter entre {DisplayNameMinLength} e {DisplayNameMaxLength} caracteres.");

        if (!Regex.IsMatch(trimmed, DisplayNamePattern))
            throw new DomainException("O nick da plataforma pode conter apenas letras, números, '.', '-' e '_', sem espaços ou caracteres especiais.");

        return trimmed;
    }

    public void PromoteRole(UserRole newRole, User adminUser, bool isTargetRootOwner = false)
    {
        if (adminUser.Role != UserRole.SuperAdmin)
            throw new DomainException("Apenas o SuperAdmin pode alterar o nível de acesso de um usuário.");

        if (isTargetRootOwner && newRole != UserRole.SuperAdmin)
            throw new DomainException("O nível de acesso do proprietário raiz (AdminSeed) não pode ser alterado.");

        Role = newRole;
    }

    public void SetRoles(IEnumerable<DotaRole>? roles, DotaRole? preferredRole)
    {
        _roles.Clear();

        var inputRoles = (roles ?? []).Distinct().ToList();
        if (inputRoles.Count == 0)
        {
            throw new DomainException("Selecione ao menos uma função no Dota 2.");
        }

        if (inputRoles.Any(r => !Enum.IsDefined(typeof(DotaRole), r)))
        {
            throw new DomainException("Uma ou mais funções informadas são inválidas.");
        }

        if (preferredRole.HasValue && !Enum.IsDefined(typeof(DotaRole), preferredRole.Value))
        {
            throw new DomainException("A função favorita informada é inválida.");
        }

        // Regra 1: Se o jogador marcou todas as 5 funções ou marcou Flex, ele é Flex
        bool hasAllFive = inputRoles.Contains(DotaRole.Carry)
                       && inputRoles.Contains(DotaRole.Mid)
                       && inputRoles.Contains(DotaRole.Offlane)
                       && inputRoles.Contains(DotaRole.SoftSupport)
                       && inputRoles.Contains(DotaRole.HardSupport);

        if (hasAllFive && !inputRoles.Contains(DotaRole.Flex))
        {
            inputRoles.Add(DotaRole.Flex);
        }

        _roles.AddRange(inputRoles);

        // Regra 2: Validação da PreferredRole
        if (preferredRole.HasValue)
        {
            if (!_roles.Contains(preferredRole.Value) && !_roles.Contains(DotaRole.Flex))
            {
                throw new DomainException($"A função favorita '{preferredRole.Value}' precisa ser uma das funções selecionadas.");
            }
            PreferredRole = preferredRole.Value;
        }
        else
        {
            PreferredRole = _roles.Contains(DotaRole.Flex) ? DotaRole.Flex : _roles.First();
        }
    }

    public void UpdateGeneralPreferences(string preferredLandingPage, User requestingUser)
    {
        if (requestingUser.Role != UserRole.SuperAdmin && requestingUser.Role != UserRole.TournamentAdmin)
            throw new DomainException("Apenas administradores podem configurar preferências gerais.");

        Preferences = new UserPreferences(preferredLandingPage);
    }

    public void SetActive(bool isActive, string? reason, User requestingUser, bool isTargetRootOwner = false)
    {
        if (requestingUser.Role != UserRole.SuperAdmin && requestingUser.Role != UserRole.TournamentAdmin)
            throw new DomainException("Apenas administradores podem alterar o status de ativação do membro.");

        if (isTargetRootOwner && !isActive)
            throw new DomainException("A conta do proprietário raiz (AdminSeed) é protegida e não pode ser desativada.");

        if (requestingUser.Id == Id && !isActive)
            throw new DomainException("Você não pode desativar sua própria conta de administrador.");

        if (Role == UserRole.SuperAdmin && requestingUser.Role != UserRole.SuperAdmin)
            throw new DomainException("Apenas outro SuperAdmin pode alterar o status de um SuperAdmin.");

        if (Role == UserRole.TournamentAdmin && requestingUser.Role != UserRole.SuperAdmin)
            throw new DomainException("Apenas um SuperAdmin pode alterar o status de um TournamentAdmin.");

        IsActive = isActive;
        StatusReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    public void SetTournamentEligibility(bool isEligible, string? reason, User requestingUser, bool isTargetRootOwner = false)
    {
        if (requestingUser.Role != UserRole.SuperAdmin && requestingUser.Role != UserRole.TournamentAdmin)
            throw new DomainException("Apenas administradores podem alterar a permissão de torneios do membro.");

        if (isTargetRootOwner && !isEligible && requestingUser.Id != Id)
            throw new DomainException("A elegibilidade do proprietário raiz (AdminSeed) não pode ser restringida por outros administradores.");

        IsTournamentEligible = isEligible;
        StatusReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    public bool EnsureRootOwnerIntegrity()
    {
        bool changed = false;
        if (Role != UserRole.SuperAdmin)
        {
            Role = UserRole.SuperAdmin;
            changed = true;
        }

        if (!IsActive)
        {
            IsActive = true;
            StatusReason = null;
            changed = true;
        }

        return changed;
    }
}

