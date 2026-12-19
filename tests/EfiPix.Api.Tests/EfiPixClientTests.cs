using System.Net;
using System.Text;
using EfiPix.Api.Clients;
using EfiPix.Api.Models;
using EfiPix.Api.Options;
using Microsoft.Extensions.Options;
using Xunit;

namespace EfiPix.Api.Tests;

/// <summary>
/// Simula a Efí sem rede: responde token e cobrança e conta as chamadas,
/// para provar também o cache de token.
/// </summary>
public sealed class FakeEfiHandler : HttpMessageHandler
{
    public int TokenCalls { get; private set; }
    public int ChargeCalls { get; private set; }
    public string? LastChargeBody { get; private set; }
    public bool FailCharge { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;

        if (path == "/oauth/token")
        {
            TokenCalls++;
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            return Json("""{"access_token":"token-de-teste","expires_in":3600}""");
        }

        if (path.StartsWith("/v2/cob/", StringComparison.Ordinal))
        {
            ChargeCalls++;
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            if (request.Content is not null)
                LastChargeBody = await request.Content.ReadAsStringAsync(cancellationToken);

            if (FailCharge)
            {
                return Json(
                    """{"mensagem":"A chave informada não faz referência à conta Efí autenticada"}""",
                    HttpStatusCode.BadRequest);
            }

            return Json("""
                {
                  "txid": "pedido12345678901234567890ab",
                  "status": "ATIVA",
                  "calendario": { "criacao": "2026-12-19T12:00:00Z", "expiracao": 3600 },
                  "valor": { "original": "49.90" },
                  "chave": "chave-pix-de-teste",
                  "pixCopiaECola": "00020101021226880014br.gov.bcb.pix"
                }
                """);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
}

public sealed class EfiPixClientTests
{
    private const string ValidTxid = "pedido12345678901234567890ab";

    private static EfiPixClient CreateClient(FakeEfiHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("https://pix-h.api.efipay.com.br") },
            Microsoft.Extensions.Options.Options.Create(new EfiPixOptions
            {
                ClientId = "client-id-de-teste",
                ClientSecret = "client-secret-de-teste",
                PixKey = "chave-pix-de-teste",
                CertificatePath = "certificado.p12"
            }),
            TimeProvider.System);

    [Fact]
    public async Task CreateCharge_ReturnsChargeWithPixCopyAndPaste()
    {
        var handler = new FakeEfiHandler();
        var client = CreateClient(handler);

        var charge = await client.CreateChargeAsync(
            new CreateChargeRequest(ValidTxid, 49.90m, "Pedido 123"));

        Assert.Equal(ValidTxid, charge.Txid);
        Assert.Equal("ATIVA", charge.Status);
        Assert.Equal(49.90m, charge.Valor);
        Assert.StartsWith("000201", charge.PixCopiaECola);
        Assert.Contains("\"original\":\"49.90\"", handler.LastChargeBody);
        Assert.Contains("chave-pix-de-teste", handler.LastChargeBody);
    }

    [Fact]
    public async Task Token_IsCachedAcrossCalls()
    {
        var handler = new FakeEfiHandler();
        var client = CreateClient(handler);

        await client.CreateChargeAsync(new CreateChargeRequest(ValidTxid, 10m, null));
        await client.GetChargeAsync(ValidTxid);

        Assert.Equal(1, handler.TokenCalls);
        Assert.Equal(2, handler.ChargeCalls);
    }

    [Fact]
    public async Task ProviderError_BecomesEfiPixExceptionWithMessage()
    {
        var handler = new FakeEfiHandler { FailCharge = true };
        var client = CreateClient(handler);

        var ex = await Assert.ThrowsAsync<EfiPixException>(() =>
            client.CreateChargeAsync(new CreateChargeRequest(ValidTxid, 10m, null)));

        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Contains("chave informada", ex.Message);
    }
}

public sealed class ChargeValidatorTests
{
    [Theory]
    [InlineData("curto")]
    [InlineData("tem-espaco-e-hifen-1234567890")]
    [InlineData("")]
    public void InvalidTxid_IsRejected(string txid)
    {
        var errors = ChargeValidator.Validate(new CreateChargeRequest(txid, 10m, null));
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void ValidRequest_HasNoErrors()
    {
        var errors = ChargeValidator.Validate(
            new CreateChargeRequest("pedido12345678901234567890ab", 49.90m, "Pedido 123"));
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10.999)]
    public void InvalidAmount_IsRejected(decimal valor)
    {
        var errors = ChargeValidator.Validate(
            new CreateChargeRequest("pedido12345678901234567890ab", valor, null));
        Assert.NotEmpty(errors);
    }
}
