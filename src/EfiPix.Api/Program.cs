using System.Security.Cryptography.X509Certificates;
using EfiPix.Api.Clients;
using EfiPix.Api.Endpoints;
using EfiPix.Api.Options;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<EfiPixOptions>(
    builder.Configuration.GetSection(EfiPixOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddHttpClient<IEfiPixClient, EfiPixClient>((sp, http) =>
    {
        var options = sp.GetRequiredService<IOptions<EfiPixOptions>>().Value;
        http.BaseAddress = new Uri(options.BaseUrl);
        http.Timeout = TimeSpan.FromSeconds(30);
    })
    .ConfigurePrimaryHttpMessageHandler(sp =>
    {
        var options = sp.GetRequiredService<IOptions<EfiPixOptions>>().Value;
        var handler = new HttpClientHandler();

        // A API Pix da Efí exige certificado do cliente (mTLS) em toda chamada.
        if (!string.IsNullOrWhiteSpace(options.CertificatePath) &&
            File.Exists(options.CertificatePath))
        {
            handler.ClientCertificates.Add(new X509Certificate2(
                options.CertificatePath,
                options.CertificatePassword,
                X509KeyStorageFlags.EphemeralKeySet));
        }

        return handler;
    });

var app = builder.Build();
app.MapChargeEndpoints();
app.Run();

// Visível para os testes de integração, se forem adicionados.
public partial class Program;
