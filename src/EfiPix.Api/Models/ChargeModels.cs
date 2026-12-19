using System.Text.RegularExpressions;

namespace EfiPix.Api.Models;

/// <summary>Pedido de criação de cobrança Pix imediata.</summary>
public sealed record CreateChargeRequest(
    string Txid,
    decimal Valor,
    string? Descricao,
    int ExpiracaoSegundos = 3600);

/// <summary>Resposta normalizada de uma cobrança Pix.</summary>
public sealed record ChargeResponse(
    string Txid,
    string Status,
    decimal Valor,
    string? PixCopiaECola,
    DateTimeOffset? CriadaEm);

public static partial class ChargeValidator
{
    // Regra da API Pix do Banco Central: txid de 26 a 35 caracteres alfanuméricos.
    [GeneratedRegex("^[a-zA-Z0-9]{26,35}$")]
    private static partial Regex TxidRegex();

    public static IReadOnlyList<string> Validate(CreateChargeRequest request)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(request.Txid) || !TxidRegex().IsMatch(request.Txid))
            errors.Add("txid deve ter de 26 a 35 caracteres alfanuméricos.");

        if (request.Valor <= 0)
            errors.Add("valor deve ser maior que zero.");

        if (decimal.Round(request.Valor, 2) != request.Valor)
            errors.Add("valor deve ter no máximo duas casas decimais.");

        if (request.ExpiracaoSegundos is < 60 or > 86400)
            errors.Add("expiracaoSegundos deve estar entre 60 e 86400.");

        if (request.Descricao is { Length: > 140 })
            errors.Add("descricao deve ter no máximo 140 caracteres.");

        return errors;
    }

    public static bool IsValidTxid(string? txid) =>
        !string.IsNullOrWhiteSpace(txid) && TxidRegex().IsMatch(txid);
}
