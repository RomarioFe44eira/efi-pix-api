using System.Text.Json;
using EfiPix.Api.Clients;
using EfiPix.Api.Models;

namespace EfiPix.Api.Endpoints;

public static class ChargeEndpoints
{
    public static void MapChargeEndpoints(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

        app.MapPost("/api/cobrancas", async (
            CreateChargeRequest request,
            IEfiPixClient client,
            CancellationToken ct) =>
        {
            var errors = ChargeValidator.Validate(request);
            if (errors.Count > 0)
                return Results.BadRequest(new { errors });

            try
            {
                var charge = await client.CreateChargeAsync(request, ct);
                return Results.Created($"/api/cobrancas/{charge.Txid}", charge);
            }
            catch (EfiPixException ex)
            {
                return Results.Json(
                    new { error = ex.Message },
                    statusCode: (int)ex.StatusCode);
            }
        });

        app.MapGet("/api/cobrancas/{txid}", async (
            string txid,
            IEfiPixClient client,
            CancellationToken ct) =>
        {
            if (!ChargeValidator.IsValidTxid(txid))
                return Results.BadRequest(new
                {
                    errors = new[] { "txid deve ter de 26 a 35 caracteres alfanuméricos." }
                });

            try
            {
                var charge = await client.GetChargeAsync(txid, ct);
                return Results.Ok(charge);
            }
            catch (EfiPixException ex)
            {
                return Results.Json(
                    new { error = ex.Message },
                    statusCode: (int)ex.StatusCode);
            }
        });

        // Notificação de Pix recebido enviada pela Efí.
        // Atenção: a notificação não traz assinatura verificável. Antes de
        // baixar um pedido como pago, confirme consultando a cobrança na Efí
        // (GET /api/cobrancas/{txid}).
        app.MapPost("/api/webhooks/efi/pix", async (
            HttpRequest request,
            ILoggerFactory loggerFactory) =>
        {
            using var json = await JsonDocument.ParseAsync(request.Body);
            var logger = loggerFactory.CreateLogger("EfiWebhook");

            if (json.RootElement.TryGetProperty("pix", out var pixArray) &&
                pixArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var pix in pixArray.EnumerateArray())
                {
                    var txid = pix.TryGetProperty("txid", out var t) ? t.GetString() : null;
                    var valor = pix.TryGetProperty("valor", out var v) ? v.GetString() : null;
                    logger.LogInformation(
                        "Pix recebido via webhook: txid={Txid} valor={Valor}", txid, valor);
                }
            }

            return Results.Ok();
        });
    }
}
