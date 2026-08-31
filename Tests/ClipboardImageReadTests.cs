// Tests/ClipboardImageReadTests.cs — lecture de la pièce jointe image (§7.13.9,
// plan 28, §3 étape 4, décisions 5, 7 et 9).
//
// Pourquoi ces tests existent : la lecture des pixels est le seul endroit du
// §7.13.9 dont la panne serait SILENCIEUSE. Toutes les autres produisent un refus
// visible ; ici, une séquence de presse-papiers qui change entre le verdict et la
// lecture ferait afficher une vignette et envoyer une AUTRE image — sans que rien
// ne le signale, ni à l'utilisateur ni au journal (point dur §5.2 du plan). D'où
// la double vérification, avant ET après, et d'où ces tests.
//
// Aucun ne touche le presse-papiers ni ne décode un bitmap : l'orchestration ne
// voit la source qu'à travers `IClipboardImageSource`, doublée ici.
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class ClipboardImageReadTests
{
    private const uint Sequence = 4242;

    /// <summary>Double de source : annonce des dimensions, compte les encodages et
    /// retient ce qu'on lui a demandé. Ne décode rien.</summary>
    private sealed class SourceFactice(int largeur, int hauteur, byte[]? jpeg) : IClipboardImageSource
    {
        public int PixelWidth => largeur;
        public int PixelHeight => hauteur;

        /// <summary>Nombre d'encodages demandés — c'est lui qui prouve qu'une image
        /// démesurée n'est JAMAIS décodée.</summary>
        internal int Encodages { get; private set; }

        /// <summary>Dimensions réclamées au dernier encodage.</summary>
        internal (int Largeur, int Hauteur) Demande { get; private set; }

        public byte[]? EncodeJpeg(int width, int height)
        {
            Encodages++;
            Demande = (width, height);
            return jpeg;
        }
    }

    /// <summary>Lecteur de séquence qui rend les valeurs fournies, dans l'ordre, et
    /// répète la dernière. Il compte ses appels : le contrat en prévoit deux.</summary>
    private sealed class SequenceFactice(params uint[] valeurs)
    {
        internal int Appels { get; private set; }

        internal uint Lire()
        {
            var valeur = valeurs[Math.Min(Appels, valeurs.Length - 1)];
            Appels++;
            return valeur;
        }
    }

    private static byte[] Octets(int taille) => new byte[taille];

    [Fact]
    public void Une_sequence_deja_changee_abandonne_sans_meme_ouvrir_le_presse_papiers()
    {
        // Vérification AVANT (décision 7) : inutile de regarder des pixels qu'on
        // jettera. `ouvert` reste faux — c'est ça, la preuve.
        var ouvert = false;
        var sequence = new SequenceFactice(Sequence + 1);

        var resultat = ClipboardImageReader.Read(Sequence, sequence.Lire, () =>
        {
            ouvert = true;
            return ClipboardImageProbe.Trouvee(new SourceFactice(800, 600, Octets(10)));
        });

        Assert.Equal(ClipboardImageStatus.Instable, resultat.Status);
        Assert.False(ouvert);
        Assert.False(resultat.IsUsable);
        Assert.NotNull(resultat.Message);
    }

    [Fact]
    public void Une_sequence_qui_change_pendant_la_lecture_abandonne_les_octets_deja_encodes()
    {
        // LE cas du §5.2 : la séquence était bonne au départ, une autre application a
        // copié pendant la lecture. Les octets existent — ils sont jetés quand même,
        // parce qu'ils ne sont pas ceux dont on connaît l'âge.
        var source = new SourceFactice(800, 600, Octets(1000));
        var sequence = new SequenceFactice(Sequence, Sequence + 1);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, () => ClipboardImageProbe.Trouvee(source));

        Assert.Equal(ClipboardImageStatus.Instable, resultat.Status);
        Assert.Null(resultat.Jpeg);
        Assert.Equal(1, source.Encodages);   // la lecture avait bien eu lieu
    }

    [Fact]
    public void Aucune_image_est_un_silence_complet()
    {
        // Étape 5 du flux : le cas le plus fréquent ne dit RIEN. Un message ici
        // deviendrait du bruit à chaque question dictée.
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, ClipboardImageProbe.Aucune);

        Assert.Equal(ClipboardImageStatus.Aucune, resultat.Status);
        Assert.Null(resultat.Message);
        Assert.Null(resultat.Jpeg);
    }

    [Fact]
    public void Un_presse_papiers_illisible_avertit_au_lieu_de_se_taire()
    {
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, ClipboardImageProbe.Illisible);

        Assert.Equal(ClipboardImageStatus.Illisible, resultat.Status);
        Assert.NotNull(resultat.Message);
    }

    [Fact]
    public void Une_image_aux_dimensions_absurdes_est_illisible_et_n_est_pas_encodee()
    {
        var source = new SourceFactice(0, 0, Octets(10));
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, () => ClipboardImageProbe.Trouvee(source));

        Assert.Equal(ClipboardImageStatus.Illisible, resultat.Status);
        Assert.Equal(0, source.Encodages);
    }

    [Fact]
    public void Une_image_demesuree_est_refusee_sans_jamais_etre_decodee()
    {
        // 8 000 × 6 000 = 48 Mpx, au-delà de la borne d'entrée : le refus porte sur
        // les dimensions ANNONCÉES (point dur §5.4), donc l'encodeur n'est pas appelé.
        var source = new SourceFactice(8000, 6000, Octets(10));
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, () => ClipboardImageProbe.Trouvee(source));

        Assert.Equal(ClipboardImageStatus.Demesuree, resultat.Status);
        Assert.Equal(0, source.Encodages);
        Assert.Equal(8000, resultat.Width);
        Assert.Contains("8000", resultat.Message!, StringComparison.Ordinal);
    }

    [Fact]
    public void Une_grande_image_est_encodee_aux_dimensions_reduites()
    {
        // 3 000 × 1 500 ⇒ grand côté posé à 1568, petit côté à l'échelle (784).
        var source = new SourceFactice(3000, 1500, Octets(2048));
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, () => ClipboardImageProbe.Trouvee(source));

        Assert.Equal(ClipboardImageStatus.Jointe, resultat.Status);
        Assert.Equal((1568, 784), source.Demande);
        Assert.Equal(1568, resultat.Width);
        Assert.Equal(784, resultat.Height);
        Assert.True(resultat.IsUsable);
        Assert.Equal(2048, resultat.Jpeg!.Length);
    }

    [Fact]
    public void Une_petite_image_est_encodee_a_sa_taille_sans_agrandissement()
    {
        var source = new SourceFactice(640, 480, Octets(512));
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, () => ClipboardImageProbe.Trouvee(source));

        Assert.Equal(ClipboardImageStatus.Jointe, resultat.Status);
        Assert.Equal((640, 480), source.Demande);
    }

    [Fact]
    public void Un_encodage_rate_est_un_avertissement_pas_une_panne()
    {
        var source = new SourceFactice(800, 600, null);
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, () => ClipboardImageProbe.Trouvee(source));

        Assert.Equal(ClipboardImageStatus.Illisible, resultat.Status);
        Assert.NotNull(resultat.Message);
    }

    [Fact]
    public void Au_dela_du_plafond_de_poids_l_image_n_est_pas_jointe()
    {
        // On ne tronque pas une image : on renonce, et on le dit.
        var source = new SourceFactice(800, 600, Octets(101));
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, () => ClipboardImageProbe.Trouvee(source), maxBytes: 100);

        Assert.Equal(ClipboardImageStatus.TropLourde, resultat.Status);
        Assert.Null(resultat.Jpeg);
        Assert.False(resultat.IsUsable);
    }

    [Fact]
    public void Le_plafond_de_poids_est_atteignable_pile_poil()
    {
        // Borne INCLUSIVE : « au-delà de 3 Mo », pas « à partir de ».
        var source = new SourceFactice(800, 600, Octets(100));
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, () => ClipboardImageProbe.Trouvee(source), maxBytes: 100);

        Assert.Equal(ClipboardImageStatus.Jointe, resultat.Status);
    }

    [Fact]
    public void Le_plafond_par_defaut_du_lecteur_vaut_trois_megaoctets()
    {
        // Sans ce test, le plafond du §7.13.9 pourrait être laissé au hasard de
        // l'appelant : c'est la valeur PAR DÉFAUT qui protège le corps de requête.
        var source = new SourceFactice(800, 600, Octets(ClipboardImageReader.MaxBytes + 1));
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, () => ClipboardImageProbe.Trouvee(source));

        Assert.Equal(3 * 1024 * 1024, ClipboardImageReader.MaxBytes);
        Assert.Equal(ClipboardImageStatus.TropLourde, resultat.Status);
    }

    [Fact]
    public void La_sequence_est_relue_exactement_deux_fois_sur_le_parcours_nominal()
    {
        // Deux relevés, ni un ni trois : un seul ne couvrirait qu'une des deux
        // fenêtres de course, et la vérification perdrait tout son sens (§5.2).
        var source = new SourceFactice(800, 600, Octets(64));
        var sequence = new SequenceFactice(Sequence);

        var resultat = ClipboardImageReader.Read(
            Sequence, sequence.Lire, () => ClipboardImageProbe.Trouvee(source));

        Assert.Equal(ClipboardImageStatus.Jointe, resultat.Status);
        Assert.Equal(2, sequence.Appels);
    }
}
