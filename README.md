# EfiPix.Api

API em **.NET 8** que integra com a **API Pix do banco Efí** (antiga Gerencianet)
para criar e consultar cobranças Pix imediatas.

Projeto de estudo e vitrine técnica: mostra como estruturar uma integração
bancária real com OAuth2, certificado mTLS, cache de token, validação de
entrada, tratamento de erros do provedor e testes automatizados, sem nenhuma
credencial no repositório.

## O que ela faz

| Método | Rota | Descrição |
| --- | --- | --- |
| `GET` | `/health` | Health check |
| `POST` | `/api/cobrancas` | Cria cobrança Pix imediata na Efí (`PUT /v2/cob/{txid}`) |
| `GET` | `/api/cobrancas/{txid}` | Consulta uma cobrança (`GET /v2/cob/{txid}`) |
| `POST` | `/api/webhooks/efi/pix` | Recebe a notificação de Pix pago da Efí |

A resposta da criação traz o `txid`, o status e o **Pix copia e cola**
(`pixCopiaECola`), pronto para exibir ao pagador.

## Como a integração funciona

A API Pix da Efí exige três coisas em toda chamada, inclusive na de token:

1. **OAuth2 client credentials** com `Client_Id` e `Client_Secret` da aplicação
   criada na conta Efí (`POST /oauth/token`, escopos `cob.write cob.read`).
2. **Certificado do cliente (mTLS)** em formato `.p12`, gerado no painel da Efí
   em *API → Meus Certificados*.
3. **Chave Pix** da conta recebedora, enviada no corpo da cobrança.

O token é reaproveitado em cache até perto de expirar, em vez de pedir um novo
a cada cobrança. Erros da Efí são traduzidos para respostas claras da API, sem
vazar detalhe interno do provedor.

Ambientes da Efí:

- Sandbox: `https://pix-h.api.efipay.com.br`
- Produção: `https://pix.api.efipay.com.br`

## Configuração

Nenhuma credencial fica no código. Configure por variáveis de ambiente
(ou *user-secrets* em desenvolvimento):

```bash
export EfiPix__ClientId="seu-client-id"
export EfiPix__ClientSecret="seu-client-secret"
export EfiPix__PixKey="sua-chave-pix"
export EfiPix__CertificatePath="/caminho/para/certificado.p12"
export EfiPix__CertificatePassword="senha-do-certificado"   # se houver
export EfiPix__BaseUrl="https://pix-h.api.efipay.com.br"    # sandbox
```

Veja também o arquivo `.env.example`.

## Rodando

```bash
dotnet run --project src/EfiPix.Api
```

Criar uma cobrança:

```bash
curl -X POST http://localhost:5000/api/cobrancas \
  -H "Content-Type: application/json" \
  -d '{
        "txid": "pedido12345678901234567890ab",
        "valor": 49.90,
        "descricao": "Pedido 123",
        "expiracaoSegundos": 3600
      }'
```

Regras de validação aplicadas antes de chamar a Efí:

- `txid`: 26 a 35 caracteres alfanuméricos (regra da API Pix do Banco Central)
- `valor`: maior que zero, com no máximo duas casas decimais
- `expiracaoSegundos`: entre 60 e 86400

## Testes

```bash
dotnet test
```

Os testes usam um `HttpMessageHandler` falso que simula a Efí, então rodam
sem rede e sem credencial. Cobrem obtenção e cache de token, criação e
consulta de cobrança, tradução de erro do provedor e as validações de entrada.
O CI no GitHub Actions compila e roda os testes a cada push.

## Estrutura

```
src/EfiPix.Api/
  Options/     configuração da integração (EfiPixOptions)
  Clients/     cliente HTTP da Efí: OAuth2, mTLS e chamadas de cobrança
  Models/      contratos de entrada e saída da API
  Endpoints/   rotas Minimal API
tests/EfiPix.Api.Tests/
```

## Segurança

- Credenciais e certificado só por variável de ambiente ou cofre de segredos,
  nunca commitados (o `.gitignore` bloqueia `.p12`, `.pem` e `.env`).
- O webhook apenas registra o recebimento; antes de baixar um pedido como
  pago, confirme a cobrança consultando a Efí, porque a notificação não traz
  assinatura verificável.
- Comece pelo sandbox: na homologação da Efí, cobranças de R$ 0,01 a R$ 10,00
  simulam o pagamento e disparam o webhook.

## Autor

Romário Ferreira — desenvolvedor de sistemas (.NET/C#, APIs, React/TypeScript
e integrações corporativas).
LinkedIn: https://www.linkedin.com/in/romariofe44eira/
