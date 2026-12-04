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
    private sealed class FakeSource(int width, int height, byte[]? jpeg) : IClipboardImageSource
    {
        public int PixelWidth => width;
        public int PixelHeight => height;

        /// <summary>Nombre d'encodages demandés — c'est lui qui prouve qu'une image
        /// démesurée n'est JAMAIS décodée.</summary>
        internal int Encodings { get; private set; }

        /// <summary>Dimensions réclamées au dernier encodage.</summary>
        internal (int Width, int Height) Request { get; private set; }

        public byte[]? EncodeJpeg(int width, int height)
        {
            Encodings++;
            Request = (width, height);
            return jpeg;
        }
    }

    /// <summary>Lecteur de séquence qui rend les valeurs fournies, dans l'ordre, et
    /// répète la dernière. Il compte ses appels : le contrat en prévoit deux.</summary>
    private sealed class FakeSequence(params uint[] values)
    {
        internal int Calls { get; private set; }

        internal uint ReadTool()
        {
            var value = values[Math.Min(Calls, values.Length - 1)];
            Calls++;
            return value;
        }
    }

    private static byte[] Bytes(int size) => new byte[size];

    [Fact]
    public void Une_sequence_deja_changee_abandonne_sans_meme_ouvrir_le_presse_papiers()
    {
        // Vérification AVANT (décision 7) : inutile de regarder des pixels qu'on
        // jettera. `ouvert` reste faux — c'est ça, la preuve.
        var open = false;
        var sequence = new FakeSequence(Sequence + 1);

        var result = ClipboardImageReader.Read(Sequence, sequence.ReadTool, () =>
        {
            open = true;
            return ClipboardImageProbe.Found(new FakeSource(800, 600, Bytes(10)));
        });

        Assert.Equal(ClipboardImageStatus.Unstable, result.Status);
        Assert.False(open);
        Assert.False(result.IsUsable);
        Assert.NotNull(result.Message);
    }

    [Fact]
    public void Une_sequence_qui_change_pendant_la_lecture_abandonne_les_octets_deja_encodes()
    {
        // LE cas du §5.2 : la séquence était bonne au départ, une autre application a
        // copié pendant la lecture. Les octets existent — ils sont jetés quand même,
        // parce qu'ils ne sont pas ceux dont on connaît l'âge.
        var source = new FakeSource(800, 600, Bytes(1000));
        var sequence = new FakeSequence(Sequence, Sequence + 1);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, () => ClipboardImageProbe.Found(source));

        Assert.Equal(ClipboardImageStatus.Unstable, result.Status);
        Assert.Null(result.Jpeg);
        Assert.Equal(1, source.Encodings);   // la lecture avait bien eu lieu
    }

    [Fact]
    public void Aucune_image_est_un_silence_complet()
    {
        // Étape 5 du flux : le cas le plus fréquent ne dit RIEN. Un message ici
        // deviendrait du bruit à chaque question dictée.
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, ClipboardImageProbe.None);

        Assert.Equal(ClipboardImageStatus.None, result.Status);
        Assert.Null(result.Message);
        Assert.Null(result.Jpeg);
    }

    [Fact]
    public void Un_presse_papiers_illisible_avertit_au_lieu_de_se_taire()
    {
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, ClipboardImageProbe.Unreadable);

        Assert.Equal(ClipboardImageStatus.Unreadable, result.Status);
        Assert.NotNull(result.Message);
    }

    [Fact]
    public void Une_image_aux_dimensions_absurdes_est_illisible_et_n_est_pas_encodee()
    {
        var source = new FakeSource(0, 0, Bytes(10));
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, () => ClipboardImageProbe.Found(source));

        Assert.Equal(ClipboardImageStatus.Unreadable, result.Status);
        Assert.Equal(0, source.Encodings);
    }

    [Fact]
    public void Une_image_demesuree_est_refusee_sans_jamais_etre_decodee()
    {
        // 8 000 × 6 000 = 48 Mpx, au-delà de la borne d'entrée : le refus porte sur
        // les dimensions ANNONCÉES (point dur §5.4), donc l'encodeur n'est pas appelé.
        var source = new FakeSource(8000, 6000, Bytes(10));
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, () => ClipboardImageProbe.Found(source));

        Assert.Equal(ClipboardImageStatus.Oversized, result.Status);
        Assert.Equal(0, source.Encodings);
        Assert.Equal(8000, result.Width);
        Assert.Contains("8000", result.Message!, StringComparison.Ordinal);
    }

    [Fact]
    public void Une_grande_image_est_encodee_aux_dimensions_reduites()
    {
        // 3 000 × 1 500 ⇒ grand côté posé à 1568, petit côté à l'échelle (784).
        var source = new FakeSource(3000, 1500, Bytes(2048));
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, () => ClipboardImageProbe.Found(source));

        Assert.Equal(ClipboardImageStatus.Attached, result.Status);
        Assert.Equal((1568, 784), source.Request);
        Assert.Equal(1568, result.Width);
        Assert.Equal(784, result.Height);
        Assert.True(result.IsUsable);
        Assert.Equal(2048, result.Jpeg!.Length);
    }

    [Fact]
    public void Une_petite_image_est_encodee_a_sa_taille_sans_agrandissement()
    {
        var source = new FakeSource(640, 480, Bytes(512));
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, () => ClipboardImageProbe.Found(source));

        Assert.Equal(ClipboardImageStatus.Attached, result.Status);
        Assert.Equal((640, 480), source.Request);
    }

    [Fact]
    public void Un_encodage_rate_est_un_avertissement_pas_une_panne()
    {
        var source = new FakeSource(800, 600, null);
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, () => ClipboardImageProbe.Found(source));

        Assert.Equal(ClipboardImageStatus.Unreadable, result.Status);
        Assert.NotNull(result.Message);
    }

    [Fact]
    public void Au_dela_du_plafond_de_poids_l_image_n_est_pas_jointe()
    {
        // On ne tronque pas une image : on renonce, et on le dit.
        var source = new FakeSource(800, 600, Bytes(101));
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, () => ClipboardImageProbe.Found(source), maxBytes: 100);

        Assert.Equal(ClipboardImageStatus.TooHeavy, result.Status);
        Assert.Null(result.Jpeg);
        Assert.False(result.IsUsable);
    }

    [Fact]
    public void Le_plafond_de_poids_est_atteignable_pile_poil()
    {
        // Borne INCLUSIVE : « au-delà de 3 Mo », pas « à partir de ».
        var source = new FakeSource(800, 600, Bytes(100));
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, () => ClipboardImageProbe.Found(source), maxBytes: 100);

        Assert.Equal(ClipboardImageStatus.Attached, result.Status);
    }

    [Fact]
    public void Le_plafond_par_defaut_du_lecteur_vaut_trois_megaoctets()
    {
        // Sans ce test, le plafond du §7.13.9 pourrait être laissé au hasard de
        // l'appelant : c'est la valeur PAR DÉFAUT qui protège le corps de requête.
        var source = new FakeSource(800, 600, Bytes(ClipboardImageReader.MaxBytes + 1));
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, () => ClipboardImageProbe.Found(source));

        Assert.Equal(3 * 1024 * 1024, ClipboardImageReader.MaxBytes);
        Assert.Equal(ClipboardImageStatus.TooHeavy, result.Status);
    }

    [Fact]
    public void La_sequence_est_relue_exactement_deux_fois_sur_le_parcours_nominal()
    {
        // Deux relevés, ni un ni trois : un seul ne couvrirait qu'une des deux
        // fenêtres de course, et la vérification perdrait tout son sens (§5.2).
        var source = new FakeSource(800, 600, Bytes(64));
        var sequence = new FakeSequence(Sequence);

        var result = ClipboardImageReader.Read(
            Sequence, sequence.ReadTool, () => ClipboardImageProbe.Found(source));

        Assert.Equal(ClipboardImageStatus.Attached, result.Status);
        Assert.Equal(2, sequence.Calls);
    }
}
