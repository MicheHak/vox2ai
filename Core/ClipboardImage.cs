// Core/ClipboardImage.cs — §7.13.9 (plan 28, §3 étape 4) : la pièce jointe image
// du presse-papiers, côté pixels.
//
// Ce fichier porte le CALCUL et l'ORCHESTRATION de la lecture — jamais les pixels
// eux-mêmes : ni bitmap, ni WPF, ni presse-papiers. Le dimensionnement ne reçoit
// que des entiers ; la lecture ne voit la source qu'à travers la couture
// `IClipboardImageSource`, dont la seule implémentation vit sur le thread STA de
// `SelectionCapture` (§7.13.9). C'est délibéré : ce qui décide de ce qui part sur
// le réseau (poids du corps de requête) et de ce que l'application alloue en
// mémoire doit être testable sans machine graphique et sans presse-papiers
// (doctrine `BuildInvocation`, Annexe D 92-93).
namespace VoxLocal.Core;

/// <summary>
/// Verdict du dimensionnement d'une image du presse-papiers (§7.13.9).
/// </summary>
internal enum ClipboardImageSizing
{
    /// <summary>L'image tient déjà sous la cible : elle est envoyée telle quelle.
    /// On ne rééchantillonne pas pour rien, et surtout on n'AGRANDIT jamais —
    /// agrandir alourdirait la requête sans ajouter un seul détail.</summary>
    Inchangee,

    /// <summary>Le grand côté dépasse la cible : les dimensions rendues sont
    /// celles du rééchantillonnage à faire.</summary>
    Reduite,

    /// <summary>Dimensions absurdes (nulles ou négatives) : rien à joindre. Une
    /// image du presse-papiers peut arriver vide ; c'est « illisible » au sens de
    /// l'étape 6 du flux, pas une exception.</summary>
    Invalide,

    /// <summary>Au-delà de la borne d'entrée : l'image est REFUSÉE sans être
    /// décodée. Le bornage porte sur l'entrée, pas sur la sortie — c'est le
    /// décodage lui-même qui coûterait (quatre octets par pixel en mémoire), donc
    /// il faut renoncer AVANT, sur les seules dimensions annoncées.</summary>
    Demesuree,
}

/// <summary>
/// Ce que rend <see cref="ClipboardImageSizingRule.Compute"/> : le verdict et,
/// quand il est favorable, les dimensions à produire.
/// </summary>
/// <param name="Verdict">Le verdict du bornage.</param>
/// <param name="Width">Largeur cible en pixels ; <c>0</c> si l'image est refusée.</param>
/// <param name="Height">Hauteur cible en pixels ; <c>0</c> si l'image est refusée.</param>
internal readonly record struct ClipboardImageTarget(
    ClipboardImageSizing Verdict,
    int Width,
    int Height)
{
    /// <summary>Y a-t-il quelque chose à joindre ?</summary>
    internal bool IsUsable =>
        Verdict is ClipboardImageSizing.Inchangee or ClipboardImageSizing.Reduite;
}

/// <summary>
/// La règle de dimensionnement de la pièce jointe image (§7.13.9), isolée de WPF
/// pour être testable : elle ne reçoit que les dimensions annoncées par le
/// presse-papiers et ne rend que des entiers.
/// </summary>
internal static class ClipboardImageSizingRule
{
    /// <summary>
    /// Cible du §7.13.9 : <b>grand côté ≤ 1568 px</b>. Au-delà, un modèle de
    /// vision rééchantillonne de toute façon — envoyer plus large ne fait que
    /// grossir le corps de la requête et allonger l'attente, sans rien apprendre
    /// au modèle.
    /// </summary>
    internal const int LongSideMax = 1568;

    /// <summary>
    /// Borne d'ENTRÉE : 40 mégapixels. Ce n'est pas la même limite que
    /// <see cref="LongSideMax"/> — celle-ci protège le réseau, celle-là protège la
    /// mémoire du poste. Une image de 40 Mpx pèse déjà ~160 Mo une fois décodée en
    /// BGRA ; au-delà, on renonce plutôt que de faire vaciller l'application pour
    /// une pièce jointe facultative.
    /// </summary>
    internal const long InputPixelMax = 40L * 1_000_000L;

    /// <summary>
    /// Calcule les dimensions cibles. Fonction PURE : aucun accès au
    /// presse-papiers, aucun décodage, aucun journal.
    /// </summary>
    /// <param name="width">Largeur annoncée par le presse-papiers, en pixels.</param>
    /// <param name="height">Hauteur annoncée, en pixels.</param>
    /// <param name="longSideMax">Cible du grand côté (paramétrable pour les tests).</param>
    /// <param name="inputPixelMax">Borne d'entrée, en pixels.</param>
    internal static ClipboardImageTarget Compute(
        int width,
        int height,
        int longSideMax = LongSideMax,
        long inputPixelMax = InputPixelMax)
    {
        if (width <= 0 || height <= 0)
            return new ClipboardImageTarget(ClipboardImageSizing.Invalide, 0, 0);

        // Produit en `long` : 60 000 × 60 000 déborde un `int`, et un débordement
        // rendrait un nombre de pixels NÉGATIF — donc « sous la borne », donc une
        // image démesurée acceptée. La panne serait muette jusqu'à l'allocation.
        if ((long)width * height > inputPixelMax)
            return new ClipboardImageTarget(ClipboardImageSizing.Demesuree, 0, 0);

        var grandCote = Math.Max(width, height);
        if (grandCote <= longSideMax)
            return new ClipboardImageTarget(ClipboardImageSizing.Inchangee, width, height);

        // Le grand côté est posé EXACTEMENT à la cible, il n'est pas calculé :
        // multiplier puis arrondir le rendrait parfois à 1567 ou 1569 selon les
        // aléas du flottant, et l'invariant « jamais plus de 1568 » ne serait plus
        // vrai par construction. Seul le petit côté est mis à l'échelle.
        var facteur = (double)longSideMax / grandCote;
        if (width >= height)
        {
            var h = Echelle(height, facteur);
            return new ClipboardImageTarget(ClipboardImageSizing.Reduite, longSideMax, h);
        }

        var l = Echelle(width, facteur);
        return new ClipboardImageTarget(ClipboardImageSizing.Reduite, l, longSideMax);
    }

    /// <summary>
    /// Met un côté à l'échelle, avec un plancher à 1 pixel : une image très
    /// allongée (20 000 × 5) donnerait un côté nul par arrondi, et une image de
    /// hauteur nulle n'est pas encodable.
    /// </summary>
    private static int Echelle(int cote, double facteur) =>
        Math.Max(1, (int)Math.Round(cote * facteur, MidpointRounding.AwayFromZero));
}

/// <summary>
/// Issue de la lecture d'une image du presse-papiers (§7.13.9, étapes 4 à 6 du
/// flux). Chaque valeur autre que <see cref="Jointe"/> mène à la MÊME conduite —
/// la question part seule — mais elles ne se disent pas de la même façon à
/// l'utilisateur : <see cref="Aucune"/> est un silence complet, les autres sont
/// un avertissement porté par l'aperçu AVANT l'envoi (décision 11).
/// </summary>
internal enum ClipboardImageStatus
{
    /// <summary>Image lue, redimensionnée, encodée : elle peut être jointe.</summary>
    Jointe,

    /// <summary>Aucune image dans le presse-papiers. Cas le plus courant, et le
    /// seul totalement muet : rien n'est affiché, rien n'est signalé (étape 5).</summary>
    Aucune,

    /// <summary>Presse-papiers inaccessible, dimensions absurdes, ou encodage
    /// impossible. Un avertissement, jamais une exception (étape 6).</summary>
    Illisible,

    /// <summary>Au-delà de la borne d'entrée (<see cref="ClipboardImageSizingRule.InputPixelMax"/>) :
    /// refusée sans être décodée.</summary>
    Demesuree,

    /// <summary>La séquence du presse-papiers a changé avant ou pendant la lecture :
    /// l'image lue n'est pas celle dont on connaît l'âge, et ce serait le seul
    /// défaut du §7.13.9 à produire un envoi <b>silencieusement faux</b>. Abandon
    /// (décision 7, point dur §5.2 du plan).</summary>
    Instable,

    /// <summary>Encodée, mais au-delà du plafond de poids : on ne tronque pas une
    /// image, on renonce à la joindre.</summary>
    TropLourde,
}

/// <summary>
/// Ce que rend <see cref="ClipboardImageReader.Read"/>. Les octets ne sont
/// renseignés que sur <see cref="ClipboardImageStatus.Jointe"/> : sur tout autre
/// verdict, rien n'est conservé en mémoire.
/// </summary>
/// <param name="Status">Le verdict de la lecture.</param>
/// <param name="Jpeg">Le JPEG en mémoire — <b>jamais écrit sur disque</b> (§13).</param>
/// <param name="Width">Largeur effective de l'image encodée, en pixels.</param>
/// <param name="Height">Hauteur effective, en pixels.</param>
/// <param name="Message">Avertissement français prêt à afficher sur l'aperçu ;
/// <c>null</c> quand il n'y a rien à dire.</param>
internal sealed record ClipboardImageAttachment(
    ClipboardImageStatus Status,
    byte[]? Jpeg = null,
    int Width = 0,
    int Height = 0,
    string? Message = null)
{
    /// <summary>Y a-t-il des octets à joindre à la question ?</summary>
    internal bool IsUsable => Status == ClipboardImageStatus.Jointe && Jpeg is { Length: > 0 };
}

/// <summary>
/// La source de pixels, vue par l'orchestration. Cette couture existe pour une
/// raison précise : la seule implémentation réelle ouvre le presse-papiers sur un
/// thread STA et manipule des bitmaps WPF, ce qu'aucun test ne peut faire sans
/// machine graphique ni presse-papiers réel. L'interface n'expose que ce dont la
/// règle a besoin — les dimensions ANNONCÉES (lues sans décoder) et la production
/// du JPEG. Elle n'offre aucun moyen d'ÉCRIRE : le presse-papiers reste en lecture
/// seule (décision 9).
/// </summary>
internal interface IClipboardImageSource
{
    /// <summary>Largeur annoncée, en pixels, sans décodage des pixels.</summary>
    int PixelWidth { get; }

    /// <summary>Hauteur annoncée, en pixels.</summary>
    int PixelHeight { get; }

    /// <summary>Rééchantillonne aux dimensions demandées et encode en JPEG, en
    /// mémoire. Rend <c>null</c> sur échec — jamais d'exception : un encodage raté
    /// est un avertissement, pas une panne.</summary>
    byte[]? EncodeJpeg(int width, int height);
}

/// <summary>
/// Ce que l'ouverture du presse-papiers a trouvé. Trois cas et non deux :
/// « aucune image » et « presse-papiers illisible » se ressemblent côté code et
/// n'ont pas du tout le même sens pour l'utilisateur — le premier est un silence
/// (étape 5), le second un avertissement (étape 6).
/// </summary>
/// <param name="Source">La source trouvée, ou <c>null</c>.</param>
/// <param name="Readable">Le presse-papiers a-t-il pu être lu ?</param>
internal readonly record struct ClipboardImageProbe(IClipboardImageSource? Source, bool Readable)
{
    /// <summary>Presse-papiers lu, mais il ne contient pas d'image.</summary>
    internal static ClipboardImageProbe Aucune() => new(null, true);

    /// <summary>Presse-papiers inaccessible malgré les reprises (§8.3).</summary>
    internal static ClipboardImageProbe Illisible() => new(null, false);

    /// <summary>Une image est là.</summary>
    internal static ClipboardImageProbe Trouvee(IClipboardImageSource source) => new(source, true);
}

/// <summary>
/// L'orchestration de la lecture d'image (§7.13.9, étape 4) : vérification de
/// séquence AVANT, ouverture, bornage, encodage, vérification de séquence APRÈS,
/// plafond de poids. Elle ne touche ni le presse-papiers ni un bitmap — tout passe
/// par les deux délégués qu'elle reçoit — donc elle se teste entièrement, y
/// compris le cas qui compte le plus : la séquence qui change en cours de route.
/// </summary>
internal static class ClipboardImageReader
{
    /// <summary>Qualité JPEG du §7.13.9 : 80. Compromis usuel pour une capture
    /// d'écran — le texte y reste lisible, le corps de la requête reste petit.
    /// Au-dessus, le poids grimpe sans que le modèle y gagne quoi que ce soit.</summary>
    internal const int JpegQuality = 80;

    /// <summary>Plafond de poids de l'image encodée : 3 Mo. C'est la DERNIÈRE
    /// borne, après le redimensionnement — une capture ramenée à 1568 px de grand
    /// côté ne l'atteint jamais, mais une image de synthèse très bruitée le
    /// pourrait, et aucun prestataire n'accepte un corps de requête sans limite. On
    /// ne tronque pas une image : on renonce à la joindre.</summary>
    internal const int MaxBytes = 3 * 1024 * 1024;

    /// <summary>
    /// Lit, dimensionne et encode l'image du presse-papiers. Appelée sur le thread
    /// STA de <c>SelectionCapture</c>, APRÈS le verdict de la sentinelle et jamais
    /// avant le <c>Ctrl+C</c> (décision 5).
    /// </summary>
    /// <param name="expectedSequence">Numéro de séquence du presse-papiers sur
    /// lequel le verdict a été rendu. Toute la lecture doit se dérouler sous ce
    /// numéro : c'est lui qui donne son sens à l'âge mesuré (décision 7).</param>
    /// <param name="currentSequence">Lecture du numéro de séquence courant
    /// (<c>GetClipboardSequenceNumber</c>) — appelée deux fois, avant et après.</param>
    /// <param name="open">Ouverture du presse-papiers, sur le thread STA.</param>
    /// <param name="longSideMax">Cible du grand côté, en pixels.</param>
    /// <param name="inputPixelMax">Borne d'entrée, en pixels.</param>
    /// <param name="maxBytes">Plafond de poids de l'image encodée, en octets.</param>
    internal static ClipboardImageAttachment Read(
        uint expectedSequence,
        Func<uint> currentSequence,
        Func<ClipboardImageProbe> open,
        int longSideMax = ClipboardImageSizingRule.LongSideMax,
        long inputPixelMax = ClipboardImageSizingRule.InputPixelMax,
        int maxBytes = MaxBytes)
    {
        ArgumentNullException.ThrowIfNull(currentSequence);
        ArgumentNullException.ThrowIfNull(open);

        // Vérification AVANT : si la séquence a déjà bougé, le presse-papiers n'est
        // plus celui du verdict. On n'ouvre même pas — inutile de regarder des
        // pixels qu'on jettera de toute façon.
        if (currentSequence() != expectedSequence)
            return Instable();

        var probe = open();
        if (!probe.Readable)
            return new ClipboardImageAttachment(
                ClipboardImageStatus.Illisible,
                Message: "Le presse-papiers n'a pas pu être lu — la question part sans image.");

        // Silence complet : c'est le cas le plus fréquent (on dicte une question
        // sans avoir rien copié), et l'annoncer serait du bruit à chaque geste.
        if (probe.Source is not IClipboardImageSource source)
            return new ClipboardImageAttachment(ClipboardImageStatus.Aucune);

        var cible = ClipboardImageSizingRule.Compute(
            source.PixelWidth, source.PixelHeight, longSideMax, inputPixelMax);

        // Démesurée : on renonce AVANT le décodage, sur les seules dimensions
        // annoncées (point dur §5.4 du plan). Des dimensions au message, jamais un
        // pixel (§13).
        if (cible.Verdict == ClipboardImageSizing.Demesuree)
            return new ClipboardImageAttachment(
                ClipboardImageStatus.Demesuree,
                Width: source.PixelWidth,
                Height: source.PixelHeight,
                Message: $"Image trop grande pour être jointe ({source.PixelWidth} × {source.PixelHeight} pixels) — " +
                         "la question part sans elle.");

        if (!cible.IsUsable)
            return new ClipboardImageAttachment(
                ClipboardImageStatus.Illisible,
                Message: "L'image du presse-papiers est illisible — la question part sans elle.");

        var jpeg = source.EncodeJpeg(cible.Width, cible.Height);

        // Vérification APRÈS la lecture des pixels (décision 7, point dur §5.2) :
        // entre le verdict et ici, une autre application a pu copier. Sans ce
        // second test, l'utilisateur verrait une vignette et VoxLocal enverrait une
        // AUTRE image — le seul défaut du §7.13.9 qui produirait un envoi
        // silencieusement faux. Testée AVANT le poids : quoi qu'on ait encodé, ce
        // ne sont pas les bons octets, on les abandonne.
        if (currentSequence() != expectedSequence)
            return Instable();

        if (jpeg is not { Length: > 0 })
            return new ClipboardImageAttachment(
                ClipboardImageStatus.Illisible,
                Message: "L'image du presse-papiers n'a pas pu être préparée — la question part sans elle.");

        if (jpeg.Length > maxBytes)
            return new ClipboardImageAttachment(
                ClipboardImageStatus.TropLourde,
                Width: cible.Width,
                Height: cible.Height,
                Message: "Image trop lourde pour être jointe — la question part sans elle.");

        return new ClipboardImageAttachment(
            ClipboardImageStatus.Jointe, jpeg, cible.Width, cible.Height);
    }

    private static ClipboardImageAttachment Instable() => new(
        ClipboardImageStatus.Instable,
        Message: "Le presse-papiers a changé pendant la lecture — l'image n'a pas été jointe.");
}

/// <summary>
/// Ce que l'aperçu doit montrer, décidé AVANT la dictée (§7.13.9, étapes 5 à 8).
/// Quatre cas et non trois : l'absence d'image n'ouvre aucune fenêtre — c'est le cas
/// le plus fréquent, et le seul totalement muet.
/// </summary>
internal enum AttachmentPlanKind
{
    /// <summary>Aucun aperçu, aucun avertissement : la question part seule, en
    /// silence (étape 5, ou fonctionnalité désarmée).</summary>
    Aucun,

    /// <summary>Vignette pleine, croix pour retirer : l'image part d'office.</summary>
    Jointe,

    /// <summary>Vignette grisée : rien ne part sans un clic sur « Joindre ».</summary>
    Grisee,

    /// <summary>Aucun pixel affiché, seulement une phrase : la dégradation est connue
    /// AVANT l'appel, donc elle se dit AVANT l'envoi (décision gelée 11).</summary>
    Avertissement,
}

/// <summary>Le verdict de <see cref="ImageAttachmentRule.Plan"/>.</summary>
/// <param name="Kind">L'état à peindre, ou <see cref="AttachmentPlanKind.Aucun"/>.</param>
/// <param name="Warning">L'avertissement français, ou <c>null</c>.</param>
internal readonly record struct AttachmentPlan(AttachmentPlanKind Kind, string? Warning)
{
    /// <summary>Faut-il ouvrir la fenêtre d'aperçu ?</summary>
    internal bool ShowsPreview => Kind != AttachmentPlanKind.Aucun;
}

/// <summary>
/// Les quatre conditions qui autorisent une pièce jointe image (§7.13.9). Trois
/// viennent des réglages, la quatrième du prestataire — et c'est une CAPACITÉ qu'on
/// lui demande, jamais son identité (§7.18.1).
/// </summary>
/// <param name="AttachImages">`ai.attachImages` — la bascule de la fonctionnalité.</param>
/// <param name="ConsentGiven">`ai.imagesConsentGiven` — le consentement distinct :
/// celui du §7.13.1 promet mot pour mot « Rien d'autre ne sort jamais », des pixels
/// le contrediraient.</param>
/// <param name="AskWhenNoSelection">§7.13.7 — sans la bascule « poser une question »,
/// il n'y a pas de question à illustrer : le geste sans sélection est refusé, et lire
/// des pixels serait lire pour rien.</param>
/// <param name="SupportsImages">La capacité du prestataire courant (§7.18.1).</param>
internal readonly record struct ImageAttachmentContext(
    bool AttachImages,
    bool ConsentGiven,
    bool AskWhenNoSelection,
    bool SupportsImages)
{
    /// <summary>L'utilisateur a-t-il demandé la fonctionnalité ? La capacité n'entre
    /// pas ici : quand elle manque, il faut encore le DIRE (étape 7).</summary>
    internal bool Wanted => AttachImages && ConsentGiven && AskWhenNoSelection;

    /// <summary>Faut-il seulement ouvrir le presse-papiers ? Sans capacité, « aucun
    /// pixel n'est même affiché » (étape 7) — donc aucun n'est lu non plus.</summary>
    internal bool ShouldRead => Wanted && SupportsImages;
}

/// <summary>
/// La décision de joindre, réduite à deux fonctions PURES (doctrine
/// <c>BuildInvocation</c>, Annexe D 92-93 : ce qui décide d'un envoi réseau se réfute
/// sans réseau). <see cref="Plan"/> tranche ce que l'utilisateur voit avant de dicter ;
/// <see cref="Attachment"/> tranche ce qui part, une fois l'état de l'aperçu lu — une
/// seule fois, sous verrou (décision gelée 10).
/// </summary>
internal static class ImageAttachmentRule
{
    /// <summary>
    /// Ce que l'aperçu montre avant la dictée. Ordre des cas : il porte le sens.
    /// La fonctionnalité désarmée est muette ; la capacité absente parle même sans
    /// image, parce que l'utilisateur a explicitement demandé des images et n'en aura
    /// jamais chez ce prestataire ; l'absence d'image est le seul silence restant.
    /// </summary>
    /// <param name="context">Réglages et capacité.</param>
    /// <param name="image">Ce que la lecture du presse-papiers a rendu, ou <c>null</c>
    /// quand elle n'a pas eu lieu.</param>
    /// <param name="freshness">L'âge du contenu courant (§7.13.9, décisions 6 à 8).</param>
    /// <param name="providerName">Nom d'affichage du prestataire, pour l'avertissement
    /// de capacité — jamais son identifiant technique.</param>
    internal static AttachmentPlan Plan(
        ImageAttachmentContext context,
        ClipboardImageAttachment? image,
        ClipboardFreshness freshness,
        string providerName)
    {
        if (!context.Wanted)
            return new AttachmentPlan(AttachmentPlanKind.Aucun, null);

        // Étape 7 — capacité absente : aucun pixel n'a été lu, aucun n'est affiché, et
        // l'avertissement NOMME le prestataire. Il tombe même sans image dans le
        // presse-papiers : c'est le réglage qui est en défaut, pas le geste.
        if (!context.SupportsImages)
            return new AttachmentPlan(
                AttachmentPlanKind.Avertissement,
                $"« {providerName} » n'accepte pas les images — la question part sans image.");

        // Étape 5 — le cas le plus fréquent : on dicte une question sans avoir rien
        // copié. Rien n'est affiché, rien n'est signalé.
        if (image is null || image.Status == ClipboardImageStatus.Aucune)
            return new AttachmentPlan(AttachmentPlanKind.Aucun, null);

        // Étape 6 — illisible, démesurée, instable ou trop lourde : la dégradation est
        // connue AVANT l'appel, elle se dit sur l'aperçu et jamais en bandeau de
        // réponse (décision gelée 11).
        if (!image.IsUsable)
            return new AttachmentPlan(AttachmentPlanKind.Avertissement, image.Message);

        // Étape 8 — la fraîcheur, et elle seule, décide du zéro clic.
        return new AttachmentPlan(
            freshness == ClipboardFreshness.Fraiche
                ? AttachmentPlanKind.Jointe
                : AttachmentPlanKind.Grisee,
            null);
    }

    /// <summary>
    /// Les octets qui partent avec la question — ou <c>null</c>. Appelée UNE FOIS en
    /// fin de dictée, avec l'état de l'aperçu lu sous son verrou (décision gelée 10).
    /// <paramref name="attached"/> ne suffit pas à lui seul : l'aperçu peut être resté
    /// ouvert sur un état grisé jamais cliqué, et surtout un verdict défavorable ne
    /// porte aucun octet — on revérifie donc la charge plutôt que la promesse.
    /// </summary>
    internal static byte[]? Attachment(ClipboardImageAttachment? image, bool attached)
        => attached && image is { } piece && piece.IsUsable ? piece.Jpeg : null;
}
