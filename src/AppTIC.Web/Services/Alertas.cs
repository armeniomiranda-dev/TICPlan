using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MimeKit;
using Quartz;

namespace AppTIC.Web.Services;

public class EmailOptions
{
    public const string Section = "Email";
    /// <summary>Servidor SMTP. Vazio = não se enviam emails (os alertas aparecem na mesma na aplicação).</summary>
    public string? Servidor { get; set; }
    public int Porta { get; set; } = 587;
    /// <summary>StartTls, SslOnConnect, Auto ou None (só para um relay interno).</summary>
    public SecureSocketOptions Seguranca { get; set; } = SecureSocketOptions.StartTls;
    public string? Utilizador { get; set; }
    public string? Password { get; set; }
    public string Remetente { get; set; } = "";
    /// <summary>Quem recebe os alertas. Vazio = todos os utilizadores Admin ativos.</summary>
    public string[] Destinatarios { get; set; } = [];
    /// <summary>Endereço da aplicação, para os links dos emails.</summary>
    public string? UrlBase { get; set; }

    public bool Configurado => !string.IsNullOrWhiteSpace(Servidor) && !string.IsNullOrWhiteSpace(Remetente);
}

public interface IEnvioEmail
{
    Task EnviarAsync(IReadOnlyList<string> destinatarios, string assunto, string texto, CancellationToken ct = default);
}

public class EnvioSmtp(IOptions<EmailOptions> opcoes) : IEnvioEmail
{
    public async Task EnviarAsync(IReadOnlyList<string> destinatarios, string assunto, string texto, CancellationToken ct = default)
    {
        var o = opcoes.Value;
        using var mensagem = new MimeMessage { Subject = assunto, Body = new TextPart("plain") { Text = texto } };
        mensagem.From.Add(MailboxAddress.Parse(o.Remetente));
        mensagem.To.AddRange(destinatarios.Select(d => MailboxAddress.Parse(d)));
        using var smtp = new SmtpClient { Timeout = 30_000 };
        await smtp.ConnectAsync(o.Servidor!, o.Porta, o.Seguranca, ct);
        if (!string.IsNullOrEmpty(o.Utilizador)) await smtp.AuthenticateAsync(o.Utilizador, o.Password ?? "", ct);
        await smtp.SendAsync(new SmtpSendRequest(mensagem), ct);
        await smtp.DisconnectAsync(true, ct);
    }
}

/// <summary>Envia por email os alertas por enviar, com novas tentativas espaçadas quando o servidor falha.</summary>
public class AlertasEmail(ApplicationDbContext db, IEnvioEmail email, IOptions<EmailOptions> opcoes, TimeProvider relogio, ILogger<AlertasEmail> logger)
{
    private const int MaxTentativas = 6;

    public async Task EnviarPendentesAsync(CancellationToken ct = default)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        // Alertas antigos não se enviam: ao configurar o SMTP não sai de uma vez tudo o que ficou para trás.
        var desde = agora.AddDays(-1);
        var pendentes = await db.Alertas.AsNoTracking().Where(a => a.EmailEnviadoEm == null && a.CriadoEm >= desde && a.EmailTentativas < MaxTentativas
            && (a.EmailProximaTentativa == null || a.EmailProximaTentativa <= agora)).OrderBy(a => a.Id).Take(20).ToListAsync(ct);
        if (pendentes.Count == 0) return;
        var destinatarios = await DestinatariosAsync(ct);
        if (destinatarios.Count == 0) { logger.LogWarning("Há alertas por enviar, mas nenhum destinatário de email."); return; }

        foreach (var a in pendentes)
        {
            // Reserva: se outra instância já pegou neste alerta, não se envia duas vezes.
            var proxima = agora.AddMinutes(5 * Math.Pow(2, a.EmailTentativas));
            var reservado = await db.Alertas.Where(x => x.Id == a.Id && x.EmailEnviadoEm == null && x.EmailTentativas == a.EmailTentativas)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.EmailTentativas, a.EmailTentativas + 1).SetProperty(x => x.EmailProximaTentativa, proxima), ct);
            if (reservado == 0) continue;
            string? erro = null;
            try
            {
                var link = a.Caminho is { } c && opcoes.Value.UrlBase is { Length: > 0 } u ? $"{Environment.NewLine}{Environment.NewLine}{u.TrimEnd('/')}/{c}" : "";
                await email.EnviarAsync(destinatarios, $"[MobtTIC] {a.Titulo}", a.Mensagem + link, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Falhou o envio do alerta {Id} por email.", a.Id);
                erro = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            }
            DateTime? enviado = erro is null ? relogio.GetUtcNow().UtcDateTime : null;
            // Sem ct: depois de enviado tem de ficar registado, senão repetia-se.
            await db.Alertas.Where(x => x.Id == a.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.EmailEnviadoEm, enviado).SetProperty(x => x.EmailErro, erro), CancellationToken.None);
        }
    }

    private async Task<List<string>> DestinatariosAsync(CancellationToken ct)
    {
        var fixos = opcoes.Value.Destinatarios.Where(d => !string.IsNullOrWhiteSpace(d)).ToList();
        if (fixos.Count > 0) return fixos;
        return await (from u in db.Users
                      join ur in db.UserRoles on u.Id equals ur.UserId
                      join r in db.Roles on ur.RoleId equals r.Id
                      where r.Name == Roles.Admin && u.Ativo && u.Email != null
                      select u.Email!).Distinct().ToListAsync(ct);
    }
}

[DisallowConcurrentExecution]
public class AlertasEmailJob(AlertasEmail alertas) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken ct) => await alertas.EnviarPendentesAsync(ct);
}
