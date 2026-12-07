namespace Tournaments.Contracts.Common;

/// <summary>
/// Contrato tipado padrão para respostas de confirmação textual (substitui objetos anônimos { message }).
/// </summary>
public record ActionMessageDto(string Message);

/// <summary>
/// Contrato tipado para retorno de upload de banner (POST /api/v1/tournaments/upload-banner).
/// </summary>
public record BannerUploadResultDto(string BannerUrl);
