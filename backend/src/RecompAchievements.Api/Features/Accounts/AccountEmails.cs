using System.Globalization;
using System.Net;
using RecompAchievements.Api.Infrastructure.Email;

namespace RecompAchievements.Api.Features.Accounts;

internal enum AccountEmailKind
{
    ConfirmEmail,
    SetPassword,
    AlreadyRegistered,
    PasswordChanged,
    PlatformConnected,
    ContentRemoved,
    AccountMuted,
    AccountDisabled,
    ReportActioned,
    ReportDismissed,
    SetApproved,
    SetApprovedPreview,
    SetReturned,
    AchievementIconRemoved,
    WallComment,
    BadgeGranted,
    AchievementsRemoved,
    AchievementsDowngraded,
    AchievementsRestored,
    GameBlocked,
    GameUnblocked,
}

// The localized account emails (English, Spanish, Brazilian Portuguese).
internal static class AccountEmails
{
    // NoteLine follows the body only when a note is given (an optional reviewer's note).
    private sealed record Copy(string Subject, string Body, string? Action = null, string? Footer = null, string? NoteLine = null);

    private sealed record Common(string Greeting, string Signature);

    private static readonly Dictionary<string, Common> Commons = new()
    {
        ["en"] = new("Hi {0},", "The RecompAchievements team"),
        ["es"] = new("Hola, {0}:", "El equipo de RecompAchievements"),
        ["pt"] = new("Olá, {0}!", "Equipe RecompAchievements"),
    };

    private static readonly Dictionary<(AccountEmailKind, string), Copy> Copies = new()
    {
        [(AccountEmailKind.ConfirmEmail, "en")] = new(
            "Confirm your RecompAchievements email",
            "Please confirm this email address for your RecompAchievements account. Once it’s confirmed, your account can collect achievements.",
            "Confirm My Email",
            "This link expires in 24 hours. If you didn’t ask for this, you can ignore this email."),
        [(AccountEmailKind.ConfirmEmail, "es")] = new(
            "Confirma tu correo de RecompAchievements",
            "Confirma esta dirección de correo para tu cuenta de RecompAchievements. Cuando esté confirmada, tu cuenta podrá conseguir logros.",
            "Confirmar mi correo",
            "Este enlace caduca en 24 horas. Si no lo pediste, ignora este correo."),
        [(AccountEmailKind.ConfirmEmail, "pt")] = new(
            "Confirme seu e-mail do RecompAchievements",
            "Confirme este endereço de e-mail para sua conta do RecompAchievements. Depois de confirmado, sua conta poderá ganhar conquistas.",
            "Confirmar meu e-mail",
            "Este link expira em 24 horas. Se você não pediu isso, ignore este e-mail."),

        [(AccountEmailKind.SetPassword, "en")] = new(
            "Set your RecompAchievements password",
            "Someone asked to set or reset the password of your RecompAchievements account. Use this link to choose a new password:",
            "Choose a Password",
            "This link expires in 1 hour and works once. If you didn’t ask for this, ignore this email; your account is unchanged."),
        [(AccountEmailKind.SetPassword, "es")] = new(
            "Elige tu contraseña de RecompAchievements",
            "Alguien pidió crear o restablecer la contraseña de tu cuenta de RecompAchievements. Usa este enlace para elegir una nueva:",
            "Elegir una contraseña",
            "Este enlace caduca en 1 hora y solo funciona una vez. Si no lo pediste, ignora este correo; tu cuenta no cambia."),
        [(AccountEmailKind.SetPassword, "pt")] = new(
            "Defina sua senha do RecompAchievements",
            "Alguém pediu para definir ou redefinir a senha da sua conta do RecompAchievements. Use este link para escolher uma nova:",
            "Escolher uma senha",
            "Este link expira em 1 hora e funciona uma vez. Se você não pediu isso, ignore este e-mail; sua conta não muda."),

        [(AccountEmailKind.AlreadyRegistered, "en")] = new(
            "You already have a RecompAchievements account",
            "Someone tried to sign up with this email, but it already has an account. If it was you, sign in, or use this link to choose a new password:",
            "Choose a Password",
            "This link expires in 1 hour and works once. If it wasn’t you, ignore this email; your account is unchanged."),
        [(AccountEmailKind.AlreadyRegistered, "es")] = new(
            "Ya tienes una cuenta de RecompAchievements",
            "Alguien intentó registrarse con este correo, pero ya tiene una cuenta. Si fuiste tú, inicia sesión o usa este enlace para elegir una contraseña nueva:",
            "Elegir una contraseña",
            "Este enlace caduca en 1 hora y solo funciona una vez. Si no fuiste tú, ignora este correo; tu cuenta no cambia."),
        [(AccountEmailKind.AlreadyRegistered, "pt")] = new(
            "Você já tem uma conta do RecompAchievements",
            "Alguém tentou se cadastrar com este e-mail, mas ele já tem uma conta. Se foi você, entre ou use este link para escolher uma nova senha:",
            "Escolher uma senha",
            "Este link expira em 1 hora e funciona uma vez. Se não foi você, ignore este e-mail; sua conta não muda."),

        [(AccountEmailKind.PasswordChanged, "en")] = new(
            "Your RecompAchievements password was changed",
            "The password of your RecompAchievements account was just set, and every device was signed out.",
            Footer: "If you didn’t do this, choose a new password with “Forgot password?” on the sign-in page and contact us at contact@recompachievements.org."),
        [(AccountEmailKind.PasswordChanged, "es")] = new(
            "Se cambió tu contraseña de RecompAchievements",
            "Se acaba de establecer la contraseña de tu cuenta de RecompAchievements y se cerró la sesión en todos los dispositivos.",
            Footer: "Si no fuiste tú, elige una contraseña nueva con «¿Olvidaste tu contraseña?» en la página de inicio de sesión y escríbenos a contact@recompachievements.org."),
        [(AccountEmailKind.PasswordChanged, "pt")] = new(
            "Sua senha do RecompAchievements foi alterada",
            "A senha da sua conta do RecompAchievements acabou de ser definida, e todos os dispositivos foram desconectados.",
            Footer: "Se não foi você, escolha uma nova senha em “Esqueceu a senha?” na página de entrada e fale conosco em contact@recompachievements.org."),

        [(AccountEmailKind.PlatformConnected, "en")] = new(
            "{1} was connected to your RecompAchievements account",
            "{1} was just connected to your RecompAchievements account, so it can now be used to sign in.",
            Footer: "If you didn’t do this, disconnect it from your account settings and contact us at contact@recompachievements.org."),
        [(AccountEmailKind.PlatformConnected, "es")] = new(
            "Se conectó {1} a tu cuenta de RecompAchievements",
            "Se acaba de conectar {1} a tu cuenta de RecompAchievements, así que ahora sirve para iniciar sesión.",
            Footer: "Si no fuiste tú, desconéctalo desde los ajustes de tu cuenta y escríbenos a contact@recompachievements.org."),
        [(AccountEmailKind.PlatformConnected, "pt")] = new(
            "{1} foi conectado à sua conta do RecompAchievements",
            "{1} acabou de ser conectado à sua conta do RecompAchievements e agora pode ser usado para entrar.",
            Footer: "Se não foi você, desconecte-o nas configurações da sua conta e fale conosco em contact@recompachievements.org."),

        [(AccountEmailKind.ContentRemoved, "en")] = new(
            "Content was removed from your RecompAchievements account",
            "A moderator removed your content because it broke our community rules. Reason: {1}",
            Footer: "If you think this was a mistake, write to contact@recompachievements.org to appeal."),
        [(AccountEmailKind.ContentRemoved, "es")] = new(
            "Se retiró contenido de tu cuenta de RecompAchievements",
            "Un moderador retiró tu contenido porque incumple nuestras normas de la comunidad. Motivo: {1}",
            Footer: "Si crees que es un error, escribe a contact@recompachievements.org para apelar."),
        [(AccountEmailKind.ContentRemoved, "pt")] = new(
            "Um conteúdo foi removido da sua conta do RecompAchievements",
            "A moderação removeu seu conteúdo porque ele viola nossas regras da comunidade. Motivo: {1}",
            Footer: "Se você acha que foi um engano, escreva para contact@recompachievements.org para recorrer."),

        [(AccountEmailKind.AccountMuted, "en")] = new(
            "Your RecompAchievements account was muted",
            "Until {2} (UTC), you can’t post comments or change your profile photo. You can still play and earn achievements. Reason: {1}",
            Footer: "If you think this was a mistake, write to contact@recompachievements.org to appeal."),
        [(AccountEmailKind.AccountMuted, "es")] = new(
            "Tu cuenta de RecompAchievements fue silenciada",
            "Hasta el {2} (UTC), no puedes publicar comentarios ni cambiar tu foto de perfil. Puedes seguir jugando y consiguiendo logros. Motivo: {1}",
            Footer: "Si crees que es un error, escribe a contact@recompachievements.org para apelar."),
        [(AccountEmailKind.AccountMuted, "pt")] = new(
            "Sua conta do RecompAchievements foi silenciada",
            "Até {2} (UTC), você não pode publicar comentários nem alterar sua foto de perfil. Você ainda pode jogar e ganhar conquistas. Motivo: {1}",
            Footer: "Se você acha que foi um engano, escreva para contact@recompachievements.org para recorrer."),

        [(AccountEmailKind.AccountDisabled, "en")] = new(
            "Your RecompAchievements account was disabled",
            "A moderator disabled your account because it broke our community rules, so you can’t sign in. Reason: {1}",
            Footer: "If you think this was a mistake, write to contact@recompachievements.org to appeal."),
        [(AccountEmailKind.AccountDisabled, "es")] = new(
            "Tu cuenta de RecompAchievements fue desactivada",
            "Un moderador desactivó tu cuenta porque incumple nuestras normas de la comunidad, así que no puedes iniciar sesión. Motivo: {1}",
            Footer: "Si crees que es un error, escribe a contact@recompachievements.org para apelar."),
        [(AccountEmailKind.AccountDisabled, "pt")] = new(
            "Sua conta do RecompAchievements foi desativada",
            "A moderação desativou sua conta porque ela viola nossas regras da comunidade, então você não pode entrar. Motivo: {1}",
            Footer: "Se você acha que foi um engano, escreva para contact@recompachievements.org para recorrer."),

        [(AccountEmailKind.ReportActioned, "en")] = new(
            "We reviewed your RecompAchievements report",
            "Thanks for your report. A moderator reviewed it and took action."),
        [(AccountEmailKind.ReportActioned, "es")] = new(
            "Revisamos tu reporte en RecompAchievements",
            "Gracias por tu reporte. Un moderador lo revisó y tomó medidas."),
        [(AccountEmailKind.ReportActioned, "pt")] = new(
            "Analisamos sua denúncia no RecompAchievements",
            "Obrigado pela denúncia. A moderação analisou o caso e tomou providências."),

        [(AccountEmailKind.ReportDismissed, "en")] = new(
            "We reviewed your RecompAchievements report",
            "Thanks for your report. A moderator reviewed it and found no violation of our community rules."),
        [(AccountEmailKind.ReportDismissed, "es")] = new(
            "Revisamos tu reporte en RecompAchievements",
            "Gracias por tu reporte. Un moderador lo revisó y no encontró ningún incumplimiento de nuestras normas de la comunidad."),
        [(AccountEmailKind.ReportDismissed, "pt")] = new(
            "Analisamos sua denúncia no RecompAchievements",
            "Obrigado pela denúncia. A moderação analisou o caso e não encontrou violação das nossas regras da comunidade."),

        [(AccountEmailKind.SetApproved, "en")] = new(
            "The achievement set for {1} is live",
            "A moderator approved the achievement set draft for {1}. It’s now the live set on RecompAchievements.",
            "Open the Developer Portal",
            NoteLine: "Their note: {3}"),
        [(AccountEmailKind.SetApproved, "es")] = new(
            "El conjunto de logros de {1} ya está publicado",
            "Un moderador aprobó el borrador del conjunto de logros de {1}. Ya es el conjunto publicado en RecompAchievements.",
            "Abrir el portal de desarrolladores",
            NoteLine: "Su nota: {3}"),
        [(AccountEmailKind.SetApproved, "pt")] = new(
            "O conjunto de conquistas de {1} foi publicado",
            "A moderação aprovou o rascunho do conjunto de conquistas de {1}. Agora ele é o conjunto publicado no RecompAchievements.",
            "Abrir o portal de desenvolvedores",
            NoteLine: "Nota: {3}"),

        [(AccountEmailKind.SetApprovedPreview, "en")] = new(
            "The achievement set for {1} is live as a preview",
            "A moderator approved the achievement set draft for {1} as a preview. Players can see it on RecompAchievements, but it doesn’t collect achievements yet. Once the set is complete and the recomp integrates the SDK, register a verified build and request publication in the developer portal.",
            "Open the Developer Portal",
            NoteLine: "Their note: {3}"),
        [(AccountEmailKind.SetApprovedPreview, "es")] = new(
            "El conjunto de logros de {1} ya se ve como vista previa",
            "Un moderador aprobó el borrador del conjunto de logros de {1} como vista previa. Los jugadores lo ven en RecompAchievements, pero todavía no registra logros. Cuando el conjunto esté completo y el recomp integre el SDK, registra una build verificada y solicita la publicación en el portal de desarrolladores.",
            "Abrir el portal de desarrolladores",
            NoteLine: "Su nota: {3}"),
        [(AccountEmailKind.SetApprovedPreview, "pt")] = new(
            "O conjunto de conquistas de {1} está visível como prévia",
            "A moderação aprovou o rascunho do conjunto de conquistas de {1} como prévia. Os jogadores podem vê-lo no RecompAchievements, mas ele ainda não registra conquistas. Quando o conjunto estiver completo e o recomp integrar o SDK, registre uma build verificada e solicite a publicação no portal de desenvolvedores.",
            "Abrir o portal de desenvolvedores",
            NoteLine: "Nota: {3}"),

        [(AccountEmailKind.SetReturned, "en")] = new(
            "The achievement set for {1} needs changes",
            "A moderator returned the achievement set draft for {1}. Their note: {3}",
            "Open the Developer Portal",
            "Edit the draft and send it for review again when it’s ready. The live set hasn’t changed."),
        [(AccountEmailKind.SetReturned, "es")] = new(
            "El conjunto de logros de {1} necesita cambios",
            "Un moderador devolvió el borrador del conjunto de logros de {1}. Su nota: {3}",
            "Abrir el portal de desarrolladores",
            "Edita el borrador y vuelve a enviarlo a revisión cuando esté listo. El conjunto publicado no ha cambiado."),
        [(AccountEmailKind.SetReturned, "pt")] = new(
            "O conjunto de conquistas de {1} precisa de alterações",
            "A moderação devolveu o rascunho do conjunto de conquistas de {1}. Nota: {3}",
            "Abrir o portal de desenvolvedores",
            "Edite o rascunho e envie-o para revisão novamente quando estiver pronto. O conjunto publicado não mudou."),

        [(AccountEmailKind.AchievementIconRemoved, "en")] = new(
            "An achievement icon was removed: {1}",
            "A moderator removed an achievement icon from {1}, and the achievement shows the placeholder again. Reason: {3}",
            "Open the Developer Portal",
            "You can upload a different icon in a new draft. The removed image can’t be used again. If you think this was a mistake, write to contact@recompachievements.org."),
        [(AccountEmailKind.AchievementIconRemoved, "es")] = new(
            "Se retiró el icono de un logro: {1}",
            "Un moderador retiró el icono de un logro de {1}, y el logro vuelve a mostrar el icono genérico. Motivo: {3}",
            "Abrir el portal de desarrolladores",
            "Puedes subir otro icono en un nuevo borrador. La imagen retirada no se puede volver a usar. Si crees que es un error, escribe a contact@recompachievements.org."),
        [(AccountEmailKind.AchievementIconRemoved, "pt")] = new(
            "O ícone de uma conquista foi removido: {1}",
            "A moderação removeu o ícone de uma conquista de {1}, e a conquista volta a mostrar o ícone genérico. Motivo: {3}",
            "Abrir o portal de desenvolvedores",
            "Você pode enviar outro ícone em um novo rascunho. A imagem removida não pode ser usada novamente. Se achar que foi um engano, escreva para contact@recompachievements.org."),

        [(AccountEmailKind.WallComment, "en")] = new(
            "{1} commented on your wall",
            "{1} left a comment on your RecompAchievements profile wall.",
            "Open Your Wall",
            "You can turn off wall comment emails in Settings."),
        [(AccountEmailKind.WallComment, "es")] = new(
            "{1} comentó en tu muro",
            "{1} dejó un comentario en el muro de tu perfil de RecompAchievements.",
            "Abrir tu muro",
            "Puedes desactivar los correos de comentarios en tu muro en Configuración."),
        [(AccountEmailKind.WallComment, "pt")] = new(
            "{1} comentou no seu mural",
            "{1} deixou um comentário no mural do seu perfil no RecompAchievements.",
            "Abrir seu mural",
            "Você pode desativar os e-mails de comentários no mural em Configurações."),

        [(AccountEmailKind.BadgeGranted, "en")] = new(
            "You earned the {1} badge",
            "The RecompAchievements team gave you the {1} badge. It's on your profile now, and you can choose which badges to feature in Settings.",
            "View Your Profile"),
        [(AccountEmailKind.BadgeGranted, "es")] = new(
            "Conseguiste la insignia {1}",
            "El equipo de RecompAchievements te dio la insignia {1}. Ya está en tu perfil, y puedes elegir qué insignias destacar en Configuración.",
            "Ver tu perfil"),
        [(AccountEmailKind.BadgeGranted, "pt")] = new(
            "Você ganhou o emblema {1}",
            "A equipe do RecompAchievements deu a você o emblema {1}. Ele já está no seu perfil, e você pode escolher quais emblemas destacar em Configurações.",
            "Ver seu perfil"),

        [(AccountEmailKind.AchievementsRemoved, "en")] = new(
            "Achievements were removed from your RecompAchievements account",
            "A moderator removed some of your achievements in {1} because they weren’t earned fairly. Reason: {3}",
            Footer: "You can earn them again by playing fairly. If you think this was a mistake, write to contact@recompachievements.org to appeal."),
        [(AccountEmailKind.AchievementsRemoved, "es")] = new(
            "Se retiraron logros de tu cuenta de RecompAchievements",
            "Un moderador retiró algunos de tus logros de {1} porque no se consiguieron de forma legítima. Motivo: {3}",
            Footer: "Puedes volver a conseguirlos jugando limpio. Si crees que es un error, escribe a contact@recompachievements.org para apelar."),
        [(AccountEmailKind.AchievementsRemoved, "pt")] = new(
            "Conquistas foram removidas da sua conta do RecompAchievements",
            "A moderação removeu algumas das suas conquistas de {1} porque não foram obtidas de forma legítima. Motivo: {3}",
            Footer: "Você pode obtê-las de novo jogando limpo. Se você acha que foi um engano, escreva para contact@recompachievements.org para recorrer."),

        [(AccountEmailKind.AchievementsDowngraded, "en")] = new(
            "Some of your RecompAchievements unlocks are now softcore",
            "A moderator changed some of your hardcore achievements in {1} to softcore because they didn’t meet the hardcore rules. Reason: {3}",
            Footer: "You keep them as softcore achievements. If you think this was a mistake, write to contact@recompachievements.org to appeal."),
        [(AccountEmailKind.AchievementsDowngraded, "es")] = new(
            "Algunos de tus logros de RecompAchievements ahora son softcore",
            "Un moderador cambió a softcore algunos de tus logros hardcore de {1} porque no cumplían las reglas del hardcore. Motivo: {3}",
            Footer: "Los conservas como logros softcore. Si crees que es un error, escribe a contact@recompachievements.org para apelar."),
        [(AccountEmailKind.AchievementsDowngraded, "pt")] = new(
            "Algumas das suas conquistas no RecompAchievements agora são softcore",
            "A moderação mudou para softcore algumas das suas conquistas hardcore de {1} porque não cumpriam as regras do hardcore. Motivo: {3}",
            Footer: "Você continua com elas como conquistas softcore. Se você acha que foi um engano, escreva para contact@recompachievements.org para recorrer."),

        [(AccountEmailKind.AchievementsRestored, "en")] = new(
            "An achievement was restored to your RecompAchievements account",
            "A moderator restored one of your achievements in {1} that had been removed or changed to softcore. Note: {3}"),
        [(AccountEmailKind.AchievementsRestored, "es")] = new(
            "Se restauró un logro en tu cuenta de RecompAchievements",
            "Un moderador restauró uno de tus logros de {1} que se había retirado o cambiado a softcore. Nota: {3}"),
        [(AccountEmailKind.AchievementsRestored, "pt")] = new(
            "Uma conquista foi restaurada na sua conta do RecompAchievements",
            "A moderação restaurou uma das suas conquistas de {1} que tinha sido removida ou mudada para softcore. Nota: {3}"),

        [(AccountEmailKind.GameBlocked, "en")] = new(
            "You can’t collect achievements in {1} for now",
            "A moderator blocked your account from collecting achievements in {1}. You can still play the game, but it won’t record achievements until the block is lifted. Reason: {3}",
            Footer: "If you think this was a mistake, write to contact@recompachievements.org to appeal."),
        [(AccountEmailKind.GameBlocked, "es")] = new(
            "Por ahora no puedes conseguir logros en {1}",
            "Un moderador bloqueó tu cuenta para conseguir logros en {1}. Puedes seguir jugando, pero no se registrarán logros hasta que se levante el bloqueo. Motivo: {3}",
            Footer: "Si crees que es un error, escribe a contact@recompachievements.org para apelar."),
        [(AccountEmailKind.GameBlocked, "pt")] = new(
            "Por enquanto você não pode obter conquistas em {1}",
            "A moderação bloqueou sua conta de obter conquistas em {1}. Você ainda pode jogar, mas nenhuma conquista será registrada até o bloqueio ser retirado. Motivo: {3}",
            Footer: "Se você acha que foi um engano, escreva para contact@recompachievements.org para recorrer."),

        [(AccountEmailKind.GameUnblocked, "en")] = new(
            "You can collect achievements in {1} again",
            "A moderator lifted the block on your account in {1}, so the game records achievements again. Note: {3}"),
        [(AccountEmailKind.GameUnblocked, "es")] = new(
            "Ya puedes volver a conseguir logros en {1}",
            "Un moderador levantó el bloqueo de tu cuenta en {1}, así que el juego vuelve a registrar logros. Nota: {3}"),
        [(AccountEmailKind.GameUnblocked, "pt")] = new(
            "Você pode obter conquistas em {1} de novo",
            "A moderação retirou o bloqueio da sua conta em {1}, então o jogo volta a registrar conquistas. Nota: {3}"),
    };

    /** Builds one email. Link is the full action URL (for kinds with a button); Detail fills "{1}"
     *  (a platform name, a moderator's reason, or a game's title), Until fills "{2}", and Note fills
     *  "{3}" (a reviewer's note). Every inserted value is HTML-encoded.
    **/
    public static EmailMessage Build(
        AccountEmailKind kind,
        string toAddress,
        string username,
        string locale,
        Uri? link = null,
        string? detail = null,
        DateTimeOffset? until = null,
        string? note = null)
    {
        var language = Commons.ContainsKey(locale) ? locale : "en";
        var common = Commons[language];
        var copy = Copies[(kind, language)];

        string Fill(string value) => string.Format(CultureInfo.InvariantCulture, value, username, detail ?? string.Empty, until?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? string.Empty, note ?? string.Empty);

        var greeting = Fill(common.Greeting);
        var subject = Fill(copy.Subject);
        var body = copy.NoteLine is not null && !string.IsNullOrWhiteSpace(note) ? $"{Fill(copy.Body)} {Fill(copy.NoteLine)}" : Fill(copy.Body);
        var url = link?.ToString();

        var text = string.Join("\n\n", new[]
        {
            greeting,
            url is null ? body : $"{body}\n{url}",
            copy.Footer,
            $"— {common.Signature}",
        }.Where(part => part is not null));

        var button = url is null || copy.Action is null
            ? string.Empty
            : $"""<p><a href="{Encode(url)}" style="display:inline-block;padding:12px 20px;background:#8b7bff;color:#0a0c14;border-radius:8px;font-weight:600;text-decoration:none">{Encode(copy.Action)}</a></p>""";
        var footer = copy.Footer is null ? string.Empty : $"<p>{Encode(copy.Footer)}</p>";

        var html = $"""
            <p>{Encode(greeting)}</p>
            <p>{Encode(body)}</p>
            {button}
            {footer}
            <p>— {Encode(common.Signature)}</p>
            """;

        return new EmailMessage(toAddress, username, subject, text, html);
    }

    // A website page link in the user's language, e.g. /es/reset-password?token=….
    public static Uri PageLink(Uri siteBaseUrl, string locale, string path, string token)
    {
        var prefix = locale is "es" or "pt" ? "/" + locale : string.Empty;
        return new Uri(siteBaseUrl, $"{prefix}{path}?token={Uri.EscapeDataString(token)}");
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
