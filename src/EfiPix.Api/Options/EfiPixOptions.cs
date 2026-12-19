namespace EfiPix.Api.Options;

/// <summary>
/// Configuração da integração com a API Pix da Efí.
/// Valores vêm de variáveis de ambiente (prefixo EfiPix__) ou user-secrets.
/// Nenhuma credencial deve ser commitada no repositório.
/// </summary>
public sealed class EfiPixOptions
{
    public const string SectionName = "EfiPix";

    /// <summary>Sandbox por padrão; produção é https://pix.api.efipay.com.br</summary>
    public string BaseUrl { get; set; } = "https://pix-h.api.efipay.com.br";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>Chave Pix da conta recebedora.</summary>
    public string PixKey { get; set; } = string.Empty;

    /// <summary>Caminho do certificado .p12 gerado no painel da Efí (mTLS).</summary>
    public string CertificatePath { get; set; } = string.Empty;

    public string? CertificatePassword { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId) &&
        !string.IsNullOrWhiteSpace(ClientSecret) &&
        !string.IsNullOrWhiteSpace(PixKey) &&
        !string.IsNullOrWhiteSpace(CertificatePath);
}
