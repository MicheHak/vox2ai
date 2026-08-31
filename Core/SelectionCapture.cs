// Core/SelectionCapture.cs — capture du texte sélectionné dans l'application active (§7.13.3).
// Seule brique neuve du lot 18 : tout le reste du parcours réutilise DictationBroker,
// AiRewriteService, FocusProbe et TextInjector sans les modifier.
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VoxLocal.Native;
using VoxLocal.Services;

namespace VoxLocal.Core;

public enum SelectionCaptureStatus
{
    Ok,                    // du texte a été copié
    NothingSelected,       // la séquence du presse-papiers n'a pas bougé : RIEN n'était sélectionné
    /// <summary>§7.13.7 — la séquence a bougé, mais la copie n'est pas du texte (une image,
    /// un fichier de l'Explorateur). Distinct de <see cref="NothingSelected"/> depuis le
    /// mode question : l'utilisateur a bel et bien DÉSIGNÉ quelque chose, sa demande porte
    /// donc sur cette sélection — ouvrir le micro pour une question serait un contresens.
    /// Les deux cas étaient confondus tant qu'ils menaient tous deux au même refus.</summary>
    NonTextual,
    ConsoleRefused,        // §7.13.2 : Ctrl+C interromprait le processus en cours
    TooLong,               // au-delà de la borne : on prévient, on ne tronque jamais
    ClipboardUnavailable,  // presse-papiers tenu par une autre application malgré les reprises
}

/// <summary>Issue d'une capture. <see cref="Message"/> est prêt à être affiché tel
/// quel en notification — en français, sans jargon.</summary>
public sealed record SelectionCaptureResult(
    SelectionCaptureStatus Status, string? Text = null, string? Message = null)
{
    public bool IsOk => Status == SelectionCaptureStatus.Ok && !string.IsNullOrWhiteSpace(Text);

    /// <summary>
    /// §7.13.9 — la pièce jointe image, lue sur le thread STA APRÈS le verdict de la
    /// sentinelle. Renseignée uniquement quand l'appelant l'a demandée, et seulement sur
    /// <see cref="SelectionCaptureStatus.NothingSelected"/> : c'est le seul statut qui ouvre
    /// une question (§7.13.7). <c>null</c> partout ailleurs — le parcours de retouche ne lit
    /// jamais un pixel (décision 3). Membre INTERNE sur un type public : la couture de
    /// lecture d'image ne fait pas partie du contrat public de la capture.
    /// </summary>
    internal ClipboardImageAttachment? Image { get; init; }

    /// <summary>
    /// §7.13.7 — cet échec de capture doit-il devenir une QUESTION plutôt qu'un refus ?
    ///
    /// Fonction pure, et c'est la même leçon qu'au lot 20 (<c>ShouldAutoCorrect</c>) : ce
    /// qui décide qu'un micro s'ouvre et qu'un texte part sur le réseau ne doit pas vivre
    /// au milieu d'une méthode asynchrone de 80 lignes, où rien ne peut s'y accrocher.
    ///
    /// UN SEUL statut ouvre le micro. <see cref="SelectionCaptureStatus.NonTextual"/> en
    /// est exclu, et c'est tout l'intérêt de l'avoir séparé : la copie a bien eu lieu,
    /// l'utilisateur a DÉSIGNÉ quelque chose (une image, un fichier), sa demande porte
    /// dessus. Les autres statuts décrivent un empêchement, pas une intention.
    /// </summary>
    public static bool ShouldAskInstead(SelectionCaptureStatus status, bool askWhenNoSelection)
        => askWhenNoSelection && status == SelectionCaptureStatus.NothingSelected;
}

/// <summary>
/// §7.13.3 — copie la sélection courante par un `Ctrl+C` synthétique, en préservant le
/// presse-papiers.
///
/// TOUT le lot tient sur un fait : un `Ctrl+C` sur une sélection vide est un no-op
/// SILENCIEUX. Le presse-papiers garde son contenu précédent et rien dans l'API ne
/// distingue « la sélection a été copiée » de « il n'y avait rien à copier ». Sans la
/// sentinelle `GetClipboardSequenceNumber`, VoxLocal retoucherait le texte copié une
/// heure plus tôt et l'écraserait par-dessus la sélection supposée.
/// </summary>
public static class SelectionCapture
{
    /// <summary>Délai maximal accordé à l'application pour honorer le Ctrl+C.
    /// Au-delà, on considère que rien n'était sélectionné (§7.13.3).</summary>
    private const int CopyTimeoutMs = 600;
    private const int PollIntervalMs = 50;

    /// <summary>
    /// Capture la sélection de <paramref name="targetWindow"/>. Appelable depuis
    /// n'importe quel thread : le travail s'exécute sur un thread STA dédié (exigence
    /// du presse-papiers, comme <see cref="TextInjector"/>), l'appelant est bloqué le
    /// temps de la séquence (~250 ms en cas de succès, ~700 ms si rien n'est copié).
    /// </summary>
    public static SelectionCaptureResult Capture(
        IntPtr targetWindow, int maxCharacters, bool preserveClipboard, Logger log,
        bool captureImage = false)
    {
        // §7.13.2 : garde structurelle. Dans une console, Ctrl+C n'est pas « copier ».
        if (Win32.IsConsoleWindow(targetWindow))
        {
            log.Info("§7.13.2 : fenêtre console au premier plan — capture refusée.");
            return new(SelectionCaptureStatus.ConsoleRefused,
                Message: "Retouche de sélection indisponible dans un terminal : Ctrl+C y interrompt le programme en cours.");
        }

        SelectionCaptureResult result = new(SelectionCaptureStatus.ClipboardUnavailable,
            Message: "Presse-papiers inaccessible — la sélection n'a pas pu être lue.");
        var thread = new Thread(() =>
        {
            try
            {
                result = CaptureCore(maxCharacters, preserveClipboard, captureImage, log);
            }
            catch (Exception ex)
            {
                log.Error("Échec inattendu de la capture de la sélection", ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();

        // §13 : le statut et une LONGUEUR, jamais le texte sélectionné.
        log.Info($"§7.13.3 : capture de la sélection — {result.Status}" +
                 (result.Text is null ? "" : $" ({result.Text.Length} caractères)"));
        // §13 : le verdict, des dimensions et un POIDS — jamais un pixel, jamais une
        // empreinte. Le cas « aucune image » ne dit rien : c'est le plus courant.
        if (result.Image is { } image && image.Status != ClipboardImageStatus.Aucune)
            log.Info($"§7.13.9 : pièce jointe image — {image.Status} " +
                     $"({image.Width}×{image.Height}, {image.Jpeg?.Length ?? 0} octets)");
        return result;
    }

    private static SelectionCaptureResult CaptureCore(
        int maxCharacters, bool preserveClipboard, bool captureImage, Logger log)
    {
        uint sequenceBefore = Win32.GetClipboardSequenceNumber();

        // 1. Mémoriser le contenu textuel actuel. Le contenu non textuel n'est pas
        //    restaurable — même doctrine qu'au §8.4 : on prévient, on ne bloque pas.
        bool hadText = false;
        bool hadNonText = false;
        string previousText = "";
        bool inspected = TryClipboard(() =>
        {
            var data = Clipboard.GetDataObject();
            if (data is null) return;
            if (data.GetDataPresent(DataFormats.UnicodeText) || data.GetDataPresent(DataFormats.Text))
            {
                hadText = true;
                previousText = Clipboard.GetText();
            }
            else if (data.GetFormats(false).Length > 0)
            {
                hadNonText = true;
            }
        });
        if (!inspected)
            return new(SelectionCaptureStatus.ClipboardUnavailable,
                Message: "Presse-papiers inaccessible — la sélection n'a pas pu être lue.");

        // 2. §7.13.3 : ATTENDRE LE RELÂCHEMENT DES MODIFICATEURS avant d'envoyer la
        //    frappe. Le raccourci se déclenche sur l'appui : avec le défaut
        //    « Ctrl + Alt + ² », Alt est encore enfoncé et l'application cible
        //    recevrait Ctrl+Alt+C — au mieux rien, au pire une autre commande.
        WaitForModifierRelease();
        SendCtrlC();

        // 3. Sonder la sentinelle. Séquence inchangée ⇒ rien n'était sélectionné :
        //    le presse-papiers n'a pas bougé, on n'y touche pas non plus.
        bool changed = false;
        for (int elapsed = 0; elapsed < CopyTimeoutMs; elapsed += PollIntervalMs)
        {
            Thread.Sleep(PollIntervalMs);
            if (Win32.GetClipboardSequenceNumber() != sequenceBefore)
            {
                changed = true;
                break;
            }
        }

        if (!changed)
        {
            // §7.13.9, décision 5 : les pixels sont lus ICI et nulle part ailleurs — APRÈS
            // le verdict de la sentinelle, jamais avant le Ctrl+C. Dans ce cas précis le
            // Ctrl+C a été un no-op : le presse-papiers est intact, l'image est bien celle
            // que l'utilisateur voyait. Rien n'y est écrit non plus (décision 9) — cette
            // branche ne restaure rien parce qu'elle n'a rien touché.
            var image = captureImage
                ? ClipboardImageReader.Read(
                    sequenceBefore, Win32.GetClipboardSequenceNumber, () => OuvrirImage(log))
                : null;
            return new(SelectionCaptureStatus.NothingSelected,
                Message: "Aucun texte sélectionné — sélectionnez du texte avant d'utiliser ce raccourci.")
            {
                Image = image,
            };
        }

        // 4. Lire, puis RESTAURER IMMÉDIATEMENT. La restauration ne doit pas attendre
        //    la fin de la dictée et de l'appel API : l'utilisateur se sert de son
        //    presse-papiers pendant ce temps-là.
        string copied = "";
        TryClipboard(() => copied = Clipboard.GetText());

        if (preserveClipboard)
        {
            // Restauration : écriture EN CLAIR, délibérément (§8.4 v1.3) — c'est le
            // contenu de l'utilisateur, l'exclure le retirerait de son propre
            // historique. La sélection capturée juste avant, elle, échappe de toute
            // façon à la mesure : c'est l'application CIBLE qui l'a copiée (§8.4,
            // limite 2), aucun format ne peut lui être attaché de l'extérieur.
            if (hadText) TryClipboard(() => Clipboard.SetText(previousText));
            else if (!hadNonText) TryClipboard(Clipboard.Clear);
            // hadNonText : rien à faire — une image ou un fichier ne se restaure pas
            // depuis ce qu'on a su lire (§8.4). L'appelant le signale à l'utilisateur.
        }

        if (string.IsNullOrWhiteSpace(copied))
        {
            // La séquence a bougé mais il n'y a pas de texte : l'application a copié
            // autre chose (un fichier dans l'Explorateur, une image). Rien à retoucher.
            log.Info("§7.13.3 : copie non textuelle — la sélection existe mais n'est pas du texte.");
            return new(SelectionCaptureStatus.NonTextual,
                Message: "La sélection ne contient pas de texte.");
        }

        if (copied.Length > maxCharacters)
            return new(SelectionCaptureStatus.TooLong,
                Message: $"Sélection trop longue ({copied.Length} caractères, maximum {maxCharacters}) — " +
                         "sélectionnez un passage plus court.");

        return new(SelectionCaptureStatus.Ok, Text: copied,
            Message: hadNonText && preserveClipboard
                ? "Le contenu non textuel du presse-papiers n'a pas pu être préservé."
                : null);
    }

    /// <summary>Boucle de reprise du presse-papiers (§8.3) : 5 tentatives, 20 ms.
    /// La MÊME que celle de TextInjector — une seconde doctrine divergerait.</summary>
    private static bool TryClipboard(Action action, int attempts = 5, int delayMs = 20)
    {
        for (int i = 0; i < attempts; i++)
        {
            try
            {
                action();
                return true;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                Thread.Sleep(delayMs);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                Thread.Sleep(delayMs);
            }
        }
        return false;
    }

    /// <summary>§8.5, §7.13.3 : attendre jusqu'à 400 ms que Maj, Alt et Win soient
    /// relâchés (Ctrl est exclu : la séquence l'enfonce elle-même). Plus long que les
    /// 200 ms de l'injection — ici la touche vient littéralement d'être pressée.</summary>
    private static void WaitForModifierRelease()
    {
        for (int elapsed = 0; elapsed < 400; elapsed += 10)
        {
            if (!Win32.IsKeyDown(Win32.VK_SHIFT) &&
                !Win32.IsKeyDown(Win32.VK_MENU) &&
                !Win32.IsKeyDown(Win32.VK_LWIN) &&
                !Win32.IsKeyDown(Win32.VK_RWIN))
                return;
            Thread.Sleep(10);
        }
    }

    /// <summary>Ordre strict : Ctrl↓, C↓, C↑, Ctrl↑ (§8.5).</summary>
    private static void SendCtrlC()
    {
        var inputs = new[]
        {
            Win32.KeyDown((ushort)Win32.VK_CONTROL),
            Win32.KeyDown((ushort)Win32.VK_C),
            Win32.KeyUp((ushort)Win32.VK_C),
            Win32.KeyUp((ushort)Win32.VK_CONTROL),
        };
        _ = Win32.SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<Win32.INPUT>());
    }

    /// <summary>
    /// §7.13.9 — cherche une image dans le presse-papiers, sur le thread STA de la capture.
    /// LECTURE SEULE (décision 9) : aucune écriture, aucune restauration à faire. Trois
    /// issues distinctes, parce qu'elles ne se disent pas de la même façon — trouvée,
    /// aucune image (silence, étape 5), presse-papiers illisible (avertissement, étape 6).
    /// </summary>
    private static ClipboardImageProbe OuvrirImage(Logger log)
    {
        try
        {
            BitmapSource? source = null;
            bool contientImage = false;
            bool lu = TryClipboard(() =>
            {
                contientImage = Clipboard.ContainsImage();
                if (contientImage) source = Clipboard.GetImage();
            });

            if (!lu)
            {
                log.Info("§7.13.9 : presse-papiers inaccessible — aucune image lue.");
                return ClipboardImageProbe.Illisible();
            }

            if (source is null)
                return contientImage ? ClipboardImageProbe.Illisible() : ClipboardImageProbe.Aucune();

            // Figer le bitmap : TransformedBitmap exige une source figée, et la source
            // vient d'un thread STA qui meurt à la fin de la capture.
            if (source.CanFreeze) source.Freeze();
            return ClipboardImageProbe.Trouvee(new BitmapClipboardImageSource(source));
        }
        catch (Exception ex)
        {
            // Une image du presse-papiers peut être malformée : le décodeur lève alors une
            // exception que la boucle de reprise du §8.3 ne couvre pas. C'est « illisible »
            // (étape 6), jamais une panne de la question.
            log.Error("§7.13.9 : lecture de l'image du presse-papiers impossible", ex);
            return ClipboardImageProbe.Illisible();
        }
    }

    /// <summary>
    /// §7.13.9 — la seule implémentation réelle d'<see cref="IClipboardImageSource"/> : un
    /// bitmap du presse-papiers, rééchantillonné puis encodé en JPEG <b>en mémoire</b>
    /// (jamais sur disque, §13). Elle vit ici, sur le thread STA de la capture, là où le
    /// presse-papiers est lisible — point dur §5.4 du plan.
    /// </summary>
    private sealed class BitmapClipboardImageSource(BitmapSource source) : IClipboardImageSource
    {
        /// <summary>Dimensions ANNONCÉES : les lire ne décode aucun pixel, ce qui permet
        /// de refuser une image démesurée avant de payer son décodage.</summary>
        public int PixelWidth => source.PixelWidth;

        /// <inheritdoc cref="PixelWidth"/>
        public int PixelHeight => source.PixelHeight;

        /// <summary>§7.13.9 : rééchantillonnage puis JPEG q80 en mémoire.</summary>
        public byte[]? EncodeJpeg(int width, int height)
        {
            try
            {
                BitmapSource image = source;
                if (width != source.PixelWidth || height != source.PixelHeight)
                    image = new TransformedBitmap(source, new ScaleTransform(
                        (double)width / source.PixelWidth, (double)height / source.PixelHeight));

                // Le JPEG n'a pas de canal alpha, et une capture d'écran arrive en Bgra32 :
                // convertir explicitement vaut mieux que de dépendre de ce que l'encodeur
                // décide d'un format qu'il ne gère pas nativement.
                var opaque = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);

                var encodeur = new JpegBitmapEncoder { QualityLevel = ClipboardImageReader.JpegQuality };
                encodeur.Frames.Add(BitmapFrame.Create(opaque));
                using var flux = new MemoryStream();
                encodeur.Save(flux);
                return flux.ToArray();
            }
            catch (Exception)
            {
                // Contrat de la couture : « null sur échec, jamais d'exception ». Un
                // encodage raté est un avertissement sur l'aperçu (étape 6), pas une panne.
                return null;
            }
        }
    }
}
