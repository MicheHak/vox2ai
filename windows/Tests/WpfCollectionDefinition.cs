// WpfCollectionDefinition.cs — la collection « WPF » ne tourne en parallèle d'AUCUNE autre.
//
// Ses tests partagent deux états du processus : le fil STA des fenêtres et la langue de
// l'interface. `Loc.Apply` (§18.3) change la culture STATIQUE que lit `Loc.T`, et les
// cultures par défaut de tous les fils : un test d'une autre classe qui comparerait un
// libellé français pendant ce temps lirait de l'anglais, au hasard de l'ordonnancement
// (relevé en relecture le 06/12/2026, Annexe D 205).
using Xunit;

namespace VoxLocal.Tests;

[CollectionDefinition("WPF", DisableParallelization = true)]
public sealed class WpfCollectionDefinition
{
}
