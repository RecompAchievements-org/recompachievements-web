using RecompAchievements.Api.Features.Games;

namespace RecompAchievements.Api.Features.Badges;

internal static class BadgeKinds
{
    public const string Award = "award";
    public const string Recognition = "recognition";
    public const string Role = "role";
    public const string Event = "event";
    public const string Contribution = "contribution";
}

internal static class BadgeKeys
{
    public const string CommunityMember = "community_member";
    public const string FirstComment = "first_comment";
    public const string AlphaTester = "alpha_tester";
    public const string Developer = "developer";
    public const string Moderator = "moderator";
    public const string Admin = "admin";
    public const string BugHunter = "bug_hunter";
    public const string CommunityTranslator = "community_translator";
    public const string SdkContributor = "sdk_contributor";
    public const string RecompPioneer = "recomp_pioneer";
}

/** One badge: Key is permanent (stored in user_badges, never renamed or reused); Kind picks the
 *  icon; Grantable badges are given by admins, the rest by the platform (BadgeAwards); Order breaks
 *  ties among equal rarity. Name and Description are shown as they are, in each site language.
**/
internal sealed record BadgeDefinition(
    string Key,
    string Kind,
    string Rarity,
    bool Grantable,
    int Order,
    LocalizedText Name,
    LocalizedText Description)
{
    public int RarityRank => Array.IndexOf(GameVocabulary.RarityTiers, Rarity);
}

/** Every badge the site awards. A new badge is one entry here with its English, Spanish, and
 *  Portuguese text; a new automatic badge also ships a migration that awards it to existing
 *  accounts that already qualify.
**/
internal static class BadgeCatalog
{
    public static readonly BadgeDefinition[] All =
    [
        new(BadgeKeys.CommunityMember, BadgeKinds.Award, "common", false, 1,
            new("Community Member", "Miembro de la comunidad", "Membro da comunidade"),
            new("Joined the RecompAchievements community.", "Se unió a la comunidad de RecompAchievements.", "Entrou para a comunidade do RecompAchievements.")),
        new(BadgeKeys.FirstComment, BadgeKinds.Award, "common", false, 2,
            new("First Comment", "Primer comentario", "Primeiro comentário"),
            new("Posted a first comment on a profile wall or a game page.", "Publicó su primer comentario en un muro de perfil o en la página de un juego.", "Publicou o primeiro comentário em um mural de perfil ou na página de um jogo.")),
        new(BadgeKeys.BugHunter, BadgeKinds.Recognition, "uncommon", true, 3,
            new("Bug Hunter", "Caza de bugs", "Caça aos bugs"),
            new("Reported bugs that were confirmed and fixed.", "Reportó errores que se confirmaron y corrigieron.", "Relatou bugs que foram confirmados e corrigidos.")),
        new(BadgeKeys.AlphaTester, BadgeKinds.Recognition, "legendary", false, 4,
            new("Alpha Tester", "Probador de la alfa", "Testador do alfa"),
            new("Joined in the platform's early days, during the alpha and the weeks after its launch.", "Se unió en los primeros días de la plataforma, durante la alfa y las semanas posteriores a su lanzamiento.", "Entrou nos primeiros dias da plataforma, durante o alfa e as semanas seguintes ao lançamento.")),
        new(BadgeKeys.Developer, BadgeKinds.Role, "rare", false, 5,
            new("Recomp Developer", "Desarrollo de recomps", "Desenvolvimento de recomps"),
            new("Develops a recomp on RecompAchievements.", "Desarrolla un recomp en RecompAchievements.", "Desenvolve um recomp no RecompAchievements.")),
        new(BadgeKeys.Moderator, BadgeKinds.Role, "rare", false, 6,
            new("Moderator", "Moderación", "Moderação"),
            new("Keeps the community safe and reviews achievement sets.", "Cuida de la comunidad y revisa los conjuntos de logros.", "Cuida da comunidade e revisa os conjuntos de conquistas.")),
        new(BadgeKeys.CommunityTranslator, BadgeKinds.Contribution, "rare", true, 7,
            new("Community Translator", "Traducción comunitaria", "Tradução comunitária"),
            new("Helps translate the site for the community.", "Ayuda a traducir el sitio para la comunidad.", "Ajuda a traduzir o site para a comunidade.")),
        new(BadgeKeys.Admin, BadgeKinds.Role, "epic", false, 8,
            new("Administrator", "Administración", "Administração"),
            new("Runs RecompAchievements.", "Administra RecompAchievements.", "Administra o RecompAchievements.")),
        new(BadgeKeys.SdkContributor, BadgeKinds.Contribution, "epic", true, 9,
            new("SDK Contributor", "Colaboración en el SDK", "Colaboração no SDK"),
            new("Made a significant contribution to the achievement SDK.", "Hizo una contribución importante al SDK de logros.", "Fez uma contribuição importante para o SDK de conquistas.")),
        new(BadgeKeys.RecompPioneer, BadgeKinds.Recognition, "legendary", true, 10,
            new("Recomp Pioneer", "Espíritu pionero", "Espírito pioneiro"),
            new("Helped launch RecompAchievements in its earliest days.", "Ayudó a lanzar RecompAchievements en sus primeros días.", "Ajudou a lançar o RecompAchievements nos primeiros dias.")),
    ];

    private static readonly Dictionary<string, BadgeDefinition> ByKey = All.ToDictionary(badge => badge.Key, StringComparer.Ordinal);

    public static BadgeDefinition? Find(string key) => ByKey.GetValueOrDefault(key);

    // Rarest first, then by catalog order.
    public static IOrderedEnumerable<T> Ranked<T>(IEnumerable<T> items, Func<T, BadgeDefinition> badge) =>
        items.OrderByDescending(item => badge(item).RarityRank).ThenBy(item => badge(item).Order);
}
