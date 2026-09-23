// UI/Glass/GlassTheme.cs — jetons de couleur du langage Liquid Glass (§7.10.2).
// Une SEULE source de vérité pour les deux thèmes : les styles XAML ne référencent
// que des DynamicResource « Glass.* », dont la valeur est réécrite ici quand le thème
// système ou les réglages d'accessibilité changent (règles 3.2 et 11.8).
//
// Pourquoi en C# plutôt qu'en deux ResourceDictionary : un dictionnaire par thème
// duplique 40 clés et laisse dériver les deux copies. Ici, chaque jeton a ses deux
// valeurs côte à côte, sur la même ligne.
using System.Windows;
using System.Windows.Media;

namespace VoxLocal.UI.Glass;

internal static class GlassTheme
{
    /// <summary>
    /// Teinte de base du matériau (règle 7, « teinte de base »). **Toujours claire**,
    /// quel que soit le thème système (§7.10.11).
    ///
    /// C'est une entorse assumée à la règle 3.2 (« les grandes surfaces s'adaptent au
    /// thème »), tranchée par l'utilisateur sur la maquette de référence : là-bas la
    /// capsule est blanche y compris sur un bureau noir. Deux raisons de le suivre —
    /// le halo coloré ressort infiniment mieux sur un verre clair que sur un verre
    /// sombre, et le badge garde la même identité d'une machine à l'autre.
    ///
    /// Conséquence structurelle : en thème sombre, les jetons de texte GLOBAUX sont
    /// clairs et deviendraient illisibles ici. Tout ce qui est posé sur le matériau
    /// doit donc utiliser les jetons `Glass.OnMaterial.*`, qui ne suivent aucun thème.
    /// </summary>
    internal static Color MaterialBase { get; } = Color.FromRgb(0xF4, 0xF6, 0xFA);

    internal static Color Accent { get; private set; } = Color.FromRgb(0x6E, 0xA8, 0xFF);

    internal static void Initialize()
    {
        GlassEnvironment.Initialize();
        Apply();
        GlassEnvironment.Changed += (_, _) => Apply();
    }

    /// <summary>Réécrit tous les jetons dans les ressources de l'application.</summary>
    internal static void Apply()
    {
        var app = Application.Current;
        if (app is null) return;

        bool dark = GlassEnvironment.IsDark;
        bool hc = GlassEnvironment.HighContrast;
        var r = app.Resources;

        Accent = dark ? Rgb(0x6E, 0xA8, 0xFF) : Rgb(0x1D, 0x5F, 0xD6);

        // ─── Posé SUR le matériau (§7.10.11) ─────────────────────────────────
        // Aucune de ces valeurs ne dépend du thème : le verre est toujours clair.
        // Elles viennent de la maquette de référence, converties des rgba() sur le
        // fond du verre (#F0F4FA) vers des couleurs opaques — un texte translucide
        // sur un fond flouté perd du contraste de façon imprévisible (règle 11.1).
        // Contraste vérifié contre le matériau le plus sombre admissible (L ≈ 0,74) :
        // #15171C donne 15,4:1, #5C626D 4,9:1, #7A808B 3,4:1 (réservé au décoratif).
        Set(r, "Glass.OnMaterial.Primary", hc ? SystemColors.WindowTextColor : Rgb(0x15, 0x17, 0x1C));
        Set(r, "Glass.OnMaterial.Secondary", hc ? SystemColors.WindowTextColor : Rgb(0x4B, 0x51, 0x5C));
        Set(r, "Glass.OnMaterial.Tertiary", hc ? SystemColors.GrayTextColor : Rgb(0x6B, 0x71, 0x7C));
        Set(r, "Glass.OnMaterial.Divider", hc ? SystemColors.WindowTextColor : Argb(0x38, 0x28, 0x2E, 0x3C));

        // Boutons de la bulle — valeurs de la maquette, telles quelles.
        SetGradient(r, "Glass.OnMaterial.Accent.Fill",
            hc ? SystemColors.HighlightColor : Argb(0xE0, 0xA8, 0xCD, 0xFF),
            hc ? SystemColors.HighlightColor : Argb(0x94, 0x62, 0x9F, 0xFF));
        SetGradient(r, "Glass.OnMaterial.Accent.Hover",
            hc ? SystemColors.HighlightColor : Argb(0xF0, 0xBC, 0xD9, 0xFF),
            hc ? SystemColors.HighlightColor : Argb(0xB4, 0x78, 0xAF, 0xFF));
        Set(r, "Glass.OnMaterial.Accent.Stroke", hc ? SystemColors.HighlightColor : Argb(0x80, 0x3A, 0x78, 0xFF));
        Set(r, "Glass.OnMaterial.Accent.Text", hc ? SystemColors.HighlightTextColor : Rgb(0x0A, 0x37, 0x82));

        SetGradient(r, "Glass.OnMaterial.Fill",
            hc ? SystemColors.ControlColor : Argb(0x9E, 0xFF, 0xFF, 0xFF),
            hc ? SystemColors.ControlColor : Argb(0x66, 0xE2, 0xE8, 0xF2));
        SetGradient(r, "Glass.OnMaterial.Fill.Hover",
            hc ? SystemColors.ControlLightColor : Argb(0xCC, 0xFF, 0xFF, 0xFF),
            hc ? SystemColors.ControlLightColor : Argb(0x8C, 0xE2, 0xE8, 0xF2));
        Set(r, "Glass.OnMaterial.Fill.Press", hc ? SystemColors.ControlDarkColor : Argb(0x2E, 0x28, 0x2E, 0x3C));
        Set(r, "Glass.OnMaterial.Stroke", hc ? SystemColors.WindowTextColor : Argb(0x9E, 0xFF, 0xFF, 0xFF));

        // Poignée de déplacement et rail du vumètre — rgba(40,46,60,.22) et
        // rgba(55,62,78,.2) de la maquette.
        Set(r, "Glass.OnMaterial.Grip", hc ? SystemColors.WindowTextColor : Argb(0x38, 0x28, 0x2E, 0x3C));
        // §7.9.3 (v1.8) — creux discret sous le texte d'une bulle au survol : « ici, un
        // double-clic ouvre l'édition ». Bleu-nuit et non gris neutre (§7.10.12) — sur un
        // matériau légèrement bleuté un gris paraît sale. Alpha volontairement sous celui
        // de `Fill.Press` : c'est une invitation, pas un contrôle.
        Set(r, "Glass.OnMaterial.Well", hc ? SystemColors.ControlLightColor : Argb(0x1C, 0x28, 0x2E, 0x3C));

        // ─── Texte ───────────────────────────────────────────────────────────
        // Règle 11.1 : contraste ≥ 4,5:1 mesuré APRÈS flou. #F2F5F9 sur le matériau
        // sombre le plus clair admissible (opacité 60 % sur fond blanc) reste ≥ 7:1.
        // Le texte secondaire est la première victime d'un fond flouté : les valeurs
        // « grises élégantes » habituelles (#525E6D, #ADB8C6) tombent sous 4,5:1 dès
        // que la surface s'assombrit un peu. Resserrées vers le texte principal.
        Set(r, "Glass.Text.Primary", hc ? SystemColors.WindowTextColor : dark ? Rgb(0xF7, 0xF9, 0xFC) : Rgb(0x06, 0x0C, 0x16));
        // #2A3341 / #DCE3EC : valeurs MESURÉES, pas choisies à l'œil. Avec le scrim
        // ci-dessous au-dessus d'un fond d'écran sombre, la surface tombe à L ≈ 0,37 ;
        // #394453 n'y donnait que 4,00:1. Voir §7.10.10.
        Set(r, "Glass.Text.Secondary", hc ? SystemColors.GrayTextColor : dark ? Rgb(0xDC, 0xE3, 0xEC) : Rgb(0x2A, 0x33, 0x41));
        Set(r, "Glass.Text.Disabled", hc ? SystemColors.GrayTextColor : dark ? Rgb(0x8B, 0x95, 0xA3) : Rgb(0x7B, 0x85, 0x92));
        Set(r, "Glass.Text.OnAccent", hc ? SystemColors.HighlightTextColor : dark ? Rgb(0x0A, 0x10, 0x1A) : Colors.White);

        // ─── Accent (règle 7.3 : deux éléments teintés par écran, maximum) ────
        Set(r, "Glass.Accent", hc ? SystemColors.HighlightColor : Accent);
        Set(r, "Glass.Accent.Fill", hc ? SystemColors.HighlightColor : Argb(dark ? 0x5C : 0x33, Accent));
        Set(r, "Glass.Accent.Fill.Hover", hc ? SystemColors.HighlightColor : Argb(dark ? 0x7A : 0x4A, Accent));
        Set(r, "Glass.Accent.Fill.Press", hc ? SystemColors.HighlightColor : Argb(dark ? 0x99 : 0x63, Accent));

        // ─── Fills posés SUR le matériau (règle 1.2 : jamais de verre sur du verre) ─
        //
        // DEUX FAMILLES, et c'est structurant (§7.10.12). Une seule ne suffit pas :
        // la première version employait partout un voile NOIR à faible alpha en thème
        // clair (`v = dark ? 0xFF : 0x00`). Conséquence constatée à l'écran par
        // l'utilisateur — « c'est très gris » : cartes, champs, boutons et onglet actif
        // assombrissaient tous le fond, si bien que la fenêtre entière convergeait vers
        // le même gris moyen, sans hiérarchie. La maquette de référence fait l'inverse
        // pour tout ce qui est POSÉ DESSUS (`rgba(255,255,255,.62)` pour une carte,
        // `.9` pour un champ) et ne garde le noir que pour ce qui est CREUSÉ DEDANS
        // (`rgba(20,26,40,.05)` au survol, `.12` pour un rail).
        //
        //   RELIEF — carte, champ, bouton, onglet actif : ça avance vers l'utilisateur,
        //            donc ça prend la lumière → BLANC en thème clair.
        //   CREUX  — rail de curseur, piste d'interrupteur, conteneur de segments,
        //            survol sur fond nu : ça s'enfonce → SOMBRE en thème clair.
        //
        // En thème sombre les deux familles restent du blanc à faible alpha : c'est le
        // fond qui est noir, la lumière ne peut venir que de là.
        int v = dark ? 0xFF : 0x00;
        Set(r, "Glass.Fill.Subtle", hc ? SystemColors.ControlColor
            : dark ? Argb(0x14, v, v, v) : Argb(0x9E, 0xFF, 0xFF, 0xFF));
        Set(r, "Glass.Fill.Standard", hc ? SystemColors.ControlColor
            : dark ? Argb(0x1F, v, v, v) : Argb(0xE6, 0xFF, 0xFF, 0xFF));
        // Survol et appui d'une surface EN RELIEF : ils la remplacent, ils ne s'y
        // superposent pas — un `Glass.Fill.Hover` sombre y peindrait un bouton blanc
        // en gris foncé au passage de la souris. Équivalent du `filter:brightness(.97)`
        // de la maquette.
        Set(r, "Glass.Surface.Hover", hc ? SystemColors.ControlLightColor
            : dark ? Argb(0x2E, v, v, v) : Argb(0xFF, 0xEC, 0xEF, 0xF4));
        Set(r, "Glass.Surface.Press", hc ? SystemColors.ControlDarkColor
            : dark ? Argb(0x3D, v, v, v) : Argb(0xFF, 0xDB, 0xE1, 0xEA));

        // Creux. En clair, teinte bleu-nuit et non noir pur : rgba(20,26,40) de la
        // maquette — un gris neutre sur un fond légèrement bleuté paraît sale.
        Set(r, "Glass.Well", hc ? SystemColors.ControlDarkColor
            : dark ? Argb(0x0D, v, v, v) : Argb(0x0D, 0x14, 0x1A, 0x28));
        Set(r, "Glass.Fill.Strong", hc ? SystemColors.ControlColor
            : dark ? Argb(0x2E, v, v, v) : Argb(0x1F, 0x14, 0x1A, 0x28));
        Set(r, "Glass.Fill.Hover", hc ? SystemColors.ControlLightColor
            : dark ? Argb(0x2A, v, v, v) : Argb(0x0F, 0x14, 0x1A, 0x28));
        Set(r, "Glass.Fill.Press", hc ? SystemColors.ControlDarkColor
            : dark ? Argb(0x3D, v, v, v) : Argb(0x1F, 0x14, 0x1A, 0x28));

        // ─── Bordures : il en faut DEUX (règle 2.3) ──────────────────────────
        Set(r, "Glass.Stroke.Soft", hc ? SystemColors.WindowTextColor : Argb(dark ? 0x24 : 0x1A, v, v, v));
        Set(r, "Glass.Stroke.Strong", hc ? SystemColors.WindowTextColor : Argb(dark ? 0x47 : 0x33, v, v, v));
        Set(r, "Glass.Divider", hc ? SystemColors.WindowTextColor : Argb(dark ? 0x1C : 0x14, v, v, v));

        // ─── Surfaces de fenêtre ─────────────────────────────────────────────
        // Scrim : voile posé sur le backdrop DWM pour garantir le contraste du texte
        // quel que soit le fond d'écran (règle 11.1, « pire fond réel »).
        // Dégradé et non aplat : un voile uniforme aplatit l'Acrylic et donne la
        // fameuse « dalle grise ». Assez dense pour tenir 4,5:1 sur le pire fond
        // réel (règle 11.1), assez léger pour laisser vivre le matériau.
        //
        // ARBITRAGE v1.6 : le voile était à 72-85 % d'opacité, pour laisser vivre le
        // matériau DWM. Au-dessus d'un bureau sombre — le cas normal quand on code —
        // 72 % de blanc sur du noir donne du GRIS À 220, pas du blanc ; la fenêtre
        // entière prenait un voile terne que l'utilisateur a immédiatement relevé.
        // Les valeurs sont désormais celles de la maquette (#F7F8FA → #EEF0F4 en clair,
        // #1B1E24 → #15171C en sombre), à 97-99 % : il reste juste ce qu'il faut de
        // transparence pour que le fond TEINTE la fenêtre, sans la décolorer.
        // Mesuré au pixel après coup, au-dessus d'un bureau sombre : fond de fenêtre à
        // 241 (maquette 242), carte 248 (250), champ 254 (253), rail creux 228 (231).
        SetGradient(r, "Glass.Window.Scrim",
            hc ? SystemColors.WindowColor : dark ? Argb(0xF8, 0x1B, 0x1E, 0x24) : Argb(0xF8, 0xF7, 0xF8, 0xFA),
            hc ? SystemColors.WindowColor : dark ? Argb(0xFC, 0x15, 0x17, 0x1C) : Argb(0xFC, 0xEE, 0xF0, 0xF4));
        // Repli quand le backdrop DWM est indisponible (Windows 10, RDP) — opaque.
        Set(r, "Glass.Window.Solid", hc ? SystemColors.WindowColor : dark ? Rgb(0x17, 0x19, 0x1F) : Rgb(0xF7, 0xF8, 0xFA));
        // Popups (menus déroulants) : fenêtres à part, sans backdrop → quasi opaques.
        Set(r, "Glass.Popup.Solid", hc ? SystemColors.WindowColor : dark ? Argb(0xF7, 0x1A, 0x21, 0x2D) : Argb(0xF7, 0xFB, 0xFC, 0xFE));

        // ─── Couleurs sémantiques (règle 7.6 : jamais la couleur SEULE) ──────
        Set(r, "Glass.State.Idle", Rgb(0x9C, 0xA3, 0xAF));
        Set(r, "Glass.State.Listening", Rgb(0xF5, 0xA5, 0x24));
        Set(r, "Glass.State.Speaking", Rgb(0xFF, 0x5A, 0x5F));
        Set(r, "Glass.State.Processing", Rgb(0x5B, 0x9B, 0xFF));
        Set(r, "Glass.State.Success", Rgb(0x30, 0xD1, 0x58));
        Set(r, "Glass.State.Error", Rgb(0xFF, 0x45, 0x3A));
        Set(r, "Glass.State.Warning", hc ? SystemColors.WindowTextColor : dark ? Rgb(0xFF, 0xB4, 0x6B) : Rgb(0xB4, 0x54, 0x09));

        // ─── Interrupteurs, actions destructrices, aperçu (§9.7) ─────────────
        // Interrupteur allumé et portion remplie d'un curseur : le dégradé violet →
        // bleu de la maquette, le même que le vumètre et la roue de l'aura. Une seule
        // famille de couleur pour « c'est actif / ça vit ». Un aplat d'accent y était
        // trop proche du rail sur les deux thèmes : la course ne se lisait pas.
        // Horizontal, dans le SENS de la course.
        SetGradientH(r, "Glass.Accent.Gradient",
            hc ? SystemColors.HighlightColor : Rgb(0x6B, 0x53, 0xF0),
            hc ? SystemColors.HighlightColor : Rgb(0x2B, 0x8F, 0xE6));
        Set(r, "Glass.Accent.Gradient.Stroke", hc ? SystemColors.HighlightColor : Argb(0x80, 0x50, 0x6E, 0xE6));

        // Destructif (règle 7.6 : la couleur ne porte jamais l'information seule — le
        // libellé dit déjà « Effacer », le rouge ne fait que le confirmer).
        Set(r, "Glass.Danger", hc ? SystemColors.WindowTextColor : dark ? Rgb(0xFF, 0x9B, 0x92) : Rgb(0xB3, 0x24, 0x1A));
        Set(r, "Glass.Danger.Fill", hc ? SystemColors.ControlColor : Argb(dark ? 0x24 : 0x16, 0xDC, 0x46, 0x3C));
        Set(r, "Glass.Danger.Fill.Hover", hc ? SystemColors.ControlLightColor : Argb(dark ? 0x3D : 0x2B, 0xDC, 0x46, 0x3C));
        Set(r, "Glass.Danger.Stroke", hc ? SystemColors.WindowTextColor : Argb(0x59, 0xDC, 0x46, 0x3C));

        // Panneau d'aperçu de l'aura (§9.7) : toujours SOMBRE, dans les deux thèmes.
        // C'est un simulateur de bureau, pas une surface d'interface — le halo et le
        // verre clair doivent s'y lire comme au-dessus d'une vraie fenêtre.
        SetGradient(r, "Glass.Preview.Surface",
            hc ? SystemColors.WindowColor : Rgb(0x23, 0x26, 0x2C),
            hc ? SystemColors.WindowColor : Rgb(0x14, 0x16, 0x1B));

        // ─── Vumètre (§5.1.7) ────────────────────────────────────────────────
        // Posé sur le matériau, donc indépendant du thème — rgba(55,62,78,.2).
        Set(r, "Glass.Meter.Track", hc ? SystemColors.ControlDarkColor : Argb(0x33, 0x37, 0x3E, 0x4E));

        // Pastille des curseurs : toujours claire, pour rester lisible sur les deux
        // thèmes (elle est posée sur un rail teinté, pas sur le fond).
        Set(r, "Glass.Knob", hc ? SystemColors.WindowTextColor : dark ? Rgb(0xEE, 0xF2, 0xF7) : Colors.White);
    }

    // ─── Aura d'énergie (§7.11) ──────────────────────────────────────────────
    // Ces palettes ne sont PAS des couleurs d'état : la pastille, le texte et le
    // vumètre disent déjà l'état (règle 7.6). L'aura dit l'ÉNERGIE — combien il se
    // passe de choses, et à quelle vitesse.
    //
    // Ce sont des ROUES : la dernière teinte se raccorde à la première (ConicWheel
    // boucle la palette), et c'est la rotation qui les anime. La première version
    // restreignait le halo à une famille bleu → violet ; la maquette de référence
    // fournie par l'utilisateur balaie au contraire le spectre entier —
    // orange → rose → violet → bleu → vert — et c'est ce qui donne le caractère.
    // La lisibilité de l'état reste portée par la VITESSE et l'INTENSITÉ, pas par
    // la teinte : écoute lente et discrète, décodage rapide et franc.
    //
    // Le même jeu sert aux deux couches : Colors → AuraLayer (roue conique),
    // Primary/Secondary → GlassSurface (balayage vu À TRAVERS le verre).

    internal sealed class AuraPalette
    {
        internal AuraPalette(double energy, double speed, params Color[] colors)
        {
            Energy = energy;
            Speed = speed;
            Colors = colors;
        }

        internal Color[] Colors { get; }

        /// <summary>Intensité au repos de cet état, 0..1.</summary>
        internal double Energy { get; }

        /// <summary>Vitesse de rotation du point chaud (1 = ~12 s le tour).</summary>
        internal double Speed { get; }

        /// <summary>
        /// §7.11.6 — cet état est une ATTENTE : la machine travaille, elle ne peut rien
        /// dire de son avancement, et l'utilisateur a besoin de savoir qu'elle est vivante.
        /// Le halo bat alors à ~1,1 s au lieu de respirer à 7 s.
        ///
        /// L'information est portée par la PALETTE et non par chaque appelant : « ça
        /// travaille » se dit au même endroit que « voici les couleurs de ce moment-là »,
        /// et les six sites qui allument une aura d'attente (badge en décodage, badge en
        /// activité réseau, bulle en retouche, en préparation, en exécution) ne peuvent
        /// pas en oublier un.
        ///
        /// Faux pour l'écoute et la parole : là c'est l'UTILISATEUR qui travaille, et le
        /// halo suit déjà le niveau du micro (§7.11.3). Faux aussi pour le succès et
        /// l'erreur, qui sont des fins, pas des attentes.
        /// </summary>
        internal bool Waiting { get; init; }

        internal Color Primary => Colors[0];

        internal Color Secondary => Colors[Colors.Length > 1 ? 1 : 0];
    }

    /// <summary>Roue complète de la maquette : violet → bleu → vert → orange → rose.
    /// C'est le même CYCLE que le `conic-gradient` du modèle (une roue n'a pas de
    /// début), tourné pour que les deux premières teintes — celles que reprend le
    /// balayage intérieur du verre — soient la paire froide plutôt que l'orange.</summary>
    private static readonly Color[] Spectrum =
    {
        Color.FromRgb(0x7C, 0x5C, 0xFF), Color.FromRgb(0x2E, 0xA6, 0xFF),
        Color.FromRgb(0x2F, 0xD9, 0xA0), Color.FromRgb(0xFF, 0x7A, 0x3D),
        Color.FromRgb(0xF0, 0x44, 0x7A),
    };

    /// <summary>
    /// §7.11.3 — la roue des ACTIONS : arc chaud resserré (~40° de teinte), volontairement
    /// pauvre là où <see cref="Spectrum"/> est riche.
    ///
    /// Elle répond à la seule question que le badge ne sait pas poser autrement : est-ce
    /// que je dicte, ou est-ce que je parle à l'IA ? Les deux raccourcis (§6.7) ouvrent le
    /// même micro et suivent la même machine à états — sans elle, rien ne les distingue
    /// avant l'appel réseau, deux à trois secondes plus tard (Annexe D 121).
    ///
    /// C'est le CONTRASTE avec le spectre entier qui porte l'information, pas la richesse
    /// de la roue. L'arc reste un arc et non un aplat, sinon la rotation se paierait pour
    /// rien ; il reste assez étroit pour être reconnu du coin de l'œil.
    /// </summary>
    private static readonly Color[] SpectrumAction =
    {
        Color.FromRgb(0xD9, 0x5A, 0x2B), Color.FromRgb(0xFF, 0x7A, 0x2E),
        Color.FromRgb(0xFF, 0xA5, 0x3D), Color.FromRgb(0xFF, 0xC2, 0x5C),
        Color.FromRgb(0xEE, 0x63, 0x2E),
    };

    /// <summary>Roue de la carte de notification : six teintes, un cran plus chaude
    /// que celle du badge (l'orange y est doublé d'un ambre).</summary>
    private static readonly Color[] SpectrumWarm =
    {
        Color.FromRgb(0x7C, 0x5C, 0xFF), Color.FromRgb(0x2E, 0xA6, 0xFF),
        Color.FromRgb(0x2F, 0xD9, 0xA0), Color.FromRgb(0xFF, 0xB0, 0x3D),
        Color.FromRgb(0xF0, 0x44, 0x7A),
    };

    /// <summary>Le micro est ouvert, rien n'arrive encore : calme, lent, discret.</summary>
    internal static readonly AuraPalette AuraListening = new(0.50, 0.85, Spectrum);

    /// <summary>La voix passe : l'aura s'enrichit et se met à respirer au niveau du
    /// micro (AuraLayer.Level). C'est le « rippling radial gradient for voice waves ».</summary>
    internal static readonly AuraPalette AuraSpeaking = new(0.68, 1.3, Spectrum);

    /// <summary>Décodage : la roue s'emballe — la transposition la plus directe du
    /// « glow qui pense » de Gemini.</summary>
    internal static readonly AuraPalette AuraThinking = new(0.85, 2.4, Spectrum) { Waiting = true };

    /// <summary>Texte inséré : une impulsion verte qui se dissipe (Burst).</summary>
    internal static readonly AuraPalette AuraSuccess = new(0.95, 1.6,
        Color.FromRgb(0x30, 0xD1, 0x58), Color.FromRgb(0x6E, 0xE7, 0xA0),
        Color.FromRgb(0x2F, 0xD9, 0xA0));

    internal static readonly AuraPalette AuraError = new(0.62, 0.8,
        Color.FromRgb(0xFF, 0x45, 0x3A), Color.FromRgb(0xFF, 0x9A, 0x6B),
        Color.FromRgb(0xF0, 0x44, 0x7A));

    // ─── Le même vocabulaire, sur la roue des actions (§7.11.3) ──────────────
    // Mêmes énergies, mêmes vitesses : l'étape se lit exactement pareil. Seule la
    // TEINTE change, et elle ne dit qu'une chose — cette dictée-là s'adresse à l'IA.

    /// <summary>Micro ouvert pour une INSTRUCTION (§7.12, §7.13, §7.14).</summary>
    internal static readonly AuraPalette AuraActionListening = new(0.50, 0.85, SpectrumAction);

    /// <summary>L'instruction est en train d'être dictée.</summary>
    internal static readonly AuraPalette AuraActionSpeaking = new(0.68, 1.3, SpectrumAction);

    /// <summary>Le décodage de l'instruction, puis l'attente réseau — du point de vue de
    /// l'utilisateur c'est la même chose : la machine travaille pour lui, ailleurs.</summary>
    internal static readonly AuraPalette AuraAction = new(0.85, 2.4, SpectrumAction) { Waiting = true };

    /// <summary>Bulle de note : la roue chaude, entretenue et LENTE — 18 s le tour
    /// dans la maquette, soit 0,5 fois la cadence du badge. Une carte persistante ne
    /// doit pas tourner comme un badge qui ne dure que le temps d'une phrase.</summary>
    internal static readonly AuraPalette AuraNote = new(0.85, 0.5, SpectrumWarm);

    /// <summary>
    /// Le violet → bleu de l'énergie, figé (aucune allocation au rendu, §7.5) et relatif
    /// à la boîte englobante, donc il s'étire avec ce qu'il remplit — exactement le
    /// `linear-gradient(90deg, …)` de la maquette. Ce sont les deux premières couleurs de
    /// <see cref="Spectrum"/> : le vumètre (§5.1.7) et l'indicateur de puissance (§7.16)
    /// appartiennent visiblement à la même famille que le halo, qu'ils décrivent.
    ///
    /// Indépendant du thème et de la palette de l'aura : c'est un jeton de RENDU, pas un
    /// jeton de surface. Le partager évite qu'un des deux contrôles dérive de l'autre.
    /// </summary>
    internal static readonly Brush EnergyFill = CreateEnergyFill();

    private static LinearGradientBrush CreateEnergyFill()
    {
        var brush = new LinearGradientBrush(
            Color.FromRgb(0x7C, 0x5C, 0xFF), Color.FromRgb(0x2E, 0xA6, 0xFF),
            new Point(0, 0.5), new Point(1, 0.5));
        brush.Freeze();
        return brush;
    }

    /// <summary>Brosse figée d'un jeton — pour le code de rendu (LevelMeter, GlassSurface).</summary>
    internal static SolidColorBrush Brush(string key)
        => Application.Current?.TryFindResource(key) as SolidColorBrush ?? Brushes.Gray;

    /// <summary>Couleur d'un jeton.</summary>
    internal static Color ColorOf(string key)
        => Application.Current?.TryFindResource(key) is SolidColorBrush b ? b.Color : Colors.Gray;

    private static void Set(ResourceDictionary r, string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        r[key] = brush;
    }

    private static void SetGradient(ResourceDictionary r, string key, Color top, Color bottom)
    {
        var brush = new LinearGradientBrush(top, bottom, new Point(0.5, 0), new Point(0.5, 1));
        brush.Freeze();
        r[key] = brush;
    }

    /// <summary>Dégradé horizontal — pour ce qui a un SENS de parcours (course d'un
    /// interrupteur, remplissage d'un rail).</summary>
    private static void SetGradientH(ResourceDictionary r, string key, Color left, Color right)
    {
        var brush = new LinearGradientBrush(left, right, new Point(0, 0.5), new Point(1, 0.5));
        brush.Freeze();
        r[key] = brush;
    }

    // Paramètres en int : les valeurs viennent souvent d'un ternaire (dark ? … : …),
    // qui n'est pas une constante et ne se convertit donc pas implicitement en byte.
    private static Color Rgb(int r, int g, int b) => Color.FromRgb((byte)r, (byte)g, (byte)b);

    private static Color Argb(int a, int r, int g, int b) => Color.FromArgb((byte)a, (byte)r, (byte)g, (byte)b);

    private static Color Argb(int a, Color c) => Color.FromArgb((byte)a, c.R, c.G, c.B);
}
