using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EfiPix.Api.Models;
using EfiPix.Api.Options;
using Microsoft.Extensions.Options;

namespace EfiPix.Api.Clients;

/// <summary>Erro retornado pela Efí, já traduzido para a nossa API.</summary>
public sealed class EfiPixException(HttpStatusCode statusCode, string message)
    : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}

public interface IEfiPixClient
{
    Task<ChargeResponse> CreateChargeAsync(CreateChargeRequest request, CancellationToken ct = default);
    Task<ChargeResponse> GetChargeAsync(string txid, CancellationToken ct = default);
}

/// <summary>
/// Cliente da API Pix da Efí.
/// Autenticação: OAuth2 client credentials (Basic) sobre mTLS, como a Efí exige
/// em todas as chamadas, inclusive na obtenção do token. O HttpClient já chega
/// com o certificado .p12 configurado no handler (ver Program.cs).
/// </summary>
public sealed class EfiPixClient(
    HttpClient http,
    IOptions<EfiPixOptions> options,
    TimeProvider clock) : IEfiPixClient
{
    private readonly EfiPixOptions _options = options.Value;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _tokenExpiresAt = DateTimeOffset.MinValue;

    public async Task<ChargeResponse> CreateChargeAsync(
        CreateChargeRequest request, CancellationToken ct = default)
    {
        var payload = new
        {
            calendario = new { expiracao = request.ExpiracaoSegundos },
            valor = new { original = request.Valor.ToString("0.00", CultureInfo.InvariantCulture) },
            chave = _options.PixKey,
            solicitacaoPagador = request.Descricao
        };

        using var response = await SendAsync(
            HttpMethod.Put, $"/v2/cob/{request.Txid}", payload, ct);
        return await ReadChargeAsync(response, ct);
    }

    public async Task<ChargeResponse> GetChargeAsync(string txid, CancellationToken ct = default)
    {
        using var response = await SendAsync(HttpMethod.Get, $"/v2/cob/{txid}", null, ct);
        return await ReadChargeAsync(response, ct);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, object? payload, CancellationToken ct)
    {
        var token = await GetTokenAsync(ct);

        using var message = new HttpRequestMessage(method, path);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (payload is not null)
            message.Content = JsonContent.Create(payload);

        var response = await http.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            response.Dispose();
            throw new EfiPixException(response.StatusCode, DescribeError(body));
        }

        return response;
    }

    /// <summary>Token OAuth2 com cache: reaproveita até 60s antes de expirar.</summary>
    private async Task<string> GetTokenAsync(CancellationToken ct)
    {
        if (_accessToken is not null && clock.GetUtcNow() < _tokenExpiresAt)
            return _accessToken;

        await _tokenLock.WaitAsync(ct);
        try
        {
            if (_accessToken is not null && clock.GetUtcNow() < _tokenExpiresAt)
                return _accessToken;

            using var message = new HttpRequestMessage(HttpMethod.Post, "/oauth/token");
            var basic = Convert.ToBase64String(
                Encoding.UTF8.GetBytes($"{_options.ClientId}:{_options.ClientSecret}"));
            message.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
            message.Content = JsonContent.Create(new
            {
                grant_type = "client_credentials",
                scope = "cob.write cob.read"
            });

            using var response = await http.SendAsync(message, ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                throw new EfiPixException(response.StatusCode,
                    $"Falha ao autenticar na Efí: {DescribeError(body)}");
            }

            using var json = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(ct));
            _accessToken = json.RootElement.GetProperty("access_token").GetString()
                ?? throw new EfiPixException(HttpStatusCode.BadGateway,
                    "A Efí não retornou access_token.");
            var expiresIn = json.RootElement.TryGetProperty("expires_in", out var exp)
                ? exp.GetInt32()
                : 3600;
            _tokenExpiresAt = clock.GetUtcNow().AddSeconds(Math.Max(30, expiresIn - 60));
            return _accessToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private static async Task<ChargeResponse> ReadChargeAsync(
        HttpResponseMessage response, CancellationToken ct)
    {
        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(ct));
        var root = json.RootElement;

        var txid = root.GetProperty("txid").GetString() ?? string.Empty;
        var status = root.TryGetProperty("status", out var st)
            ? st.GetString() ?? string.Empty
            : string.Empty;
        var valor = root.TryGetProperty("valor", out var v) &&
                    v.TryGetProperty("original", out var original) &&
                    decimal.TryParse(original.GetString(),
                        NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 0m;
        var copiaECola = root.TryGetProperty("pixCopiaECola", out var pix)
            ? pix.GetString()
            : null;
        DateTimeOffset? criadaEm = null;
        if (root.TryGetProperty("calendario", out var cal) &&
            cal.TryGetProperty("criacao", out var criacao) &&
            DateTimeOffset.TryParse(criacao.GetString(),
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var when))
        {
            criadaEm = when;
        }

        return new ChargeResponse(txid, status, valor, copiaECola, criadaEm);
    }

    private static string DescribeError(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.TryGetProperty("mensagem", out var msg))
                return msg.GetString() ?? "Erro retornado pela Efí.";
            if (json.RootElement.TryGetProperty("error_description", out var desc))
                return desc.GetString() ?? "Erro retornado pela Efí.";
        }
        catch (JsonException)
        {
            // corpo não-JSON: cai na mensagem genérica abaixo
        }

        return "Erro retornado pela Efí.";
    }
}
