# Liquid Glass — Règles de conception et d'implémentation

> Référence de travail pour reproduire le langage visuel Apple (iOS 26 → iOS 27) dans une application WPF / .NET.
> Sources primaires : sessions WWDC25 « Meet Liquid Glass » (219) et « Get to know the new design system » (356), Human Interface Guidelines § Materials, refinements annoncés à la WWDC26 (juin 2026).
> Dernière mise à jour : juillet 2026.

---

## 0. Les trois règles cardinales

Si vous ne retenez que trois choses :

1. **La réfraction se fait sur les bords, pas au centre.** Sans déformation de bord, ce n'est pas du Liquid Glass, c'est du glassmorphism de 2015.
2. **Les coins doivent être continus (squircle).** Un `CornerRadius` circulaire trahit immédiatement l'imitation.
3. **Le verre ne vit que dans la couche navigation.** Du verre sur le contenu = hiérarchie détruite et illisibilité.

---

## 1. Architecture — où le verre a le droit d'exister

```
┌────────────────────────────────────────────┐
│  COUCHE VERRE                              │  ← Liquid Glass UNIQUEMENT ici
│  toolbars · tab bar · sidebar · menus      │
│  popovers · boutons flottants · overlays   │
├────────────────────────────────────────────┤
│  COUCHE CONTENU                            │  ← jamais de verre
│  listes · cards · tableaux · médias · texte│
└────────────────────────────────────────────┘
```

| # | Règle | Détail |
|---|---|---|
| 1.1 | **Navigation uniquement** | Le verre est réservé à la couche fonctionnelle qui flotte au-dessus du contenu. Une liste ou une card en verre entre en compétition avec le reste et brouille la hiérarchie. |
| 1.2 | **Jamais de verre sur du verre** | Empiler deux surfaces de verre rend l'interface encombrée et confuse. Ce qui se pose sur du verre utilise des fills translucides, de la transparence et de la vibrancy — pas le matériau. |
| 1.3 | **Un seul plan flottant** | Tous les éléments de verre doivent se lire comme appartenant à la même plaque au-dessus du contenu, y compris pendant les transitions. |
| 1.4 | **Pas d'intersection au repos** | À l'ouverture d'un écran, aucun élément de contenu ne doit être coincé sous une surface de verre. On repositionne ou redimensionne le **contenu**, pas le verre. |
| 1.5 | **Matériau sur le contrôle, pas ses enfants** | Pour un contrôle custom, appliquez le matériau au contrôle lui-même, jamais à ses vues internes. |
| 1.6 | **Pas de verre plein écran** | Le verre est une couche d'outillage, pas un fond d'écran. |

---

## 2. Optique du matériau — les couches à reproduire

Le matériau n'est pas un flou. Les matériaux précédents **dispersaient** la lumière ; celui-ci la **courbe, la sculpte et la concentre**.

### 2.1 Réfraction (lensing) — la signature

| Paramètre | Valeur cible |
|---|---|
| Zone de déformation | bande de **8–15 %** du plus petit côté, depuis le bord |
| Centre de la surface | **aucune déformation** — reste net |
| Profil | gradient d'un bevel arrondi ; les pixels sont poussés le long de la normale |
| Amplitude | proportionnelle à l'« épaisseur » perçue (voir 3.1) |

### 2.2 Flou et saturation

| Paramètre | Valeur |
|---|---|
| Rayon de flou | **12–18 px** (plafond absolu ~40 px, mais la lisibilité chute bien avant) |
| Saturation | **+60 à +80 %** — c'est ce qui donne l'impression de verre plutôt que de brouillard |

### 2.3 Bordures — il en faut **deux**

| Couche | Valeur indicative |
|---|---|
| Highlight interne | blanc ~50 % sur le bord supérieur, s'atténuant vers le bas, épaisseur 1 px |
| Liseré externe sombre | noir ~15 %, 0,5–1 px — **ajout iOS 27, apporte l'essentiel de la séparation** |

### 2.4 Highlights spéculaires

- Des sources lumineuses virtuelles produisent des reflets qui répondent à la géométrie de la forme.
- Lors d'interactions, la lumière se déplace autour du matériau et en définit la silhouette.
- Sur mobile, les reflets répondent au mouvement de l'appareil. Sur desktop, remplacez par une réponse à la position du curseur (subtile).
- iOS 27 a **augmenté la luminosité des speculars** par rapport à iOS 26.

### 2.5 Ombre adaptative

| Contexte sous la surface | Ombre |
|---|---|
| Texte / contenu dense | **augmenter** l'opacité |
| Fond clair uni | **diminuer** l'opacité |

Base de départ : `0 8px 32px rgba(0,0,0,0.12)`, modulée dynamiquement.

### 2.6 Illumination interne

Au toucher / au clic, le matériau s'illumine **de l'intérieur** : la lueur part du point de contact, se propage dans l'élément, puis vers les éléments de verre voisins.

### 2.7 Matérialisation

L'apparition et la disparition se font en **modulant l'amplitude de réfraction**, pas par un fondu d'opacité. Un `Opacity: 0 → 1` casse immédiatement l'illusion optique.

---

## 3. Adaptativité

### 3.1 La taille change la matière

| Taille de l'élément | Comportement |
|---|---|
| **Petit** (bouton, tab bar, nav bar) | plus transparent, plus dynamique, bascule clair/sombre |
| **Grand** (menu, sidebar, sheet) | simule un matériau **plus épais** : ombres plus profondes et plus riches, réfraction plus prononcée, diffusion de lumière plus douce, plus opaque |

### 3.2 Bascule clair / sombre

| Élément | Bascule ? |
|---|---|
| Petits éléments (nav bar, tab bar, boutons) | **Oui**, selon le contenu derrière |
| Grands éléments (menus, sidebars) | **Non** — surface trop grande, la transition serait distrayante ; ils s'adaptent sans basculer |
| Symboles et glyphes posés dessus | **Oui**, en miroir du verre, pour maximiser le contraste |

### 3.3 Lumière ambiante

Sur les grandes surfaces (sidebar), la lumière des contenus colorés voisins **déborde** subtilement sur la surface. Le débordement affecte aussi l'ombre, comme dans le monde physique.

### 3.4 Focus

Quand une fenêtre perd le focus, le verre change d'apparence et **recule visuellement** pour guider l'attention.

---

## 4. Les deux variantes — ne jamais les mélanger

| | **Regular** | **Clear** |
|---|---|---|
| Usage | par défaut, 95 % des cas | exception |
| Adaptativité | complète | **aucune** |
| Transparence | variable | fixe, élevée |
| Contraintes | aucune : toute taille, tout contenu dessous, tout contenu dessus | **exige une couche d'assombrissement** sous les symboles et labels |

**Clear ne s'utilise que si les trois conditions sont réunies :**

1. L'élément est au-dessus d'un contenu riche en médias ;
2. La couche de contenu ne souffre pas de l'ajout d'un dimming ;
3. Le contenu posé dessus est gras et lumineux.

> Si l'élément a une petite empreinte, un dimming **localisé** suffit et préserve la vivacité du contenu autour.

**Règle absolue :** ne jamais mélanger Regular et Clear dans un même groupe de contrôles.

---

## 5. Séparation UI / contenu — scroll edge effects

Sans cette couche, tout le système visuel s'effondre.

| # | Règle |
|---|---|
| 5.1 | Quand le contenu défile sous une surface de verre, l'effet **dissout progressivement le contenu dans le fond**, ce qui soulève visuellement le verre. |
| 5.2 | **Soft** (défaut) : transition graduelle. À utiliser dans la quasi-totalité des cas. Sur contenu sombre, l'effet applique un **assombrissement** au lieu d'un fondu. |
| 5.3 | **Hard** : effet appliqué uniformément sur toute la hauteur de la barre. Réservé aux en-têtes épinglés, textes interactifs et contrôles sans fond nécessitant une séparation forte. |
| 5.4 | **Un seul effet par vue.** Ne jamais les mélanger ni les empiler. |
| 5.5 | Ce n'est **pas décoratif** : l'effet ne bloque ni n'assombrit comme un overlay. Il ne sert que là où il y a des éléments d'UI flottants. |
| 5.6 | En layout à panneaux multiples, chaque panneau peut avoir le sien — mais **hauteurs identiques** pour préserver l'alignement. |

---

## 6. Géométrie et concentricité

### 6.1 Trois formes autorisées, pas une de plus

| Type | Rayon |
|---|---|
| **Fixe** | rayon constant |
| **Capsule** | rayon = **moitié de la hauteur** du conteneur |
| **Concentrique** | `rayon_interne = rayon_parent − padding` |

### 6.2 Règles

| # | Règle |
|---|---|
| 6.1 | **Coins continus obligatoires** (squircle / superellipse). Approximation : points de contrôle Bézier étendus à ~1,5 × r ; équivalent d'un corner smoothing ≈ 60 %. |
| 6.2 | Surveillez les coins **pincés ou évasés** : ils créent une tension et cassent l'équilibre. Cas typique : conteneur imbriqué (image dans une card). Si ça semble faux, la forme doit être concentrique. |
| 6.3 | Pattern **concentrique + fallback** : la valeur concentrique s'applique quand le composant est imbriqué, le rayon de repli quand il est isolé. |
| 6.4 | Près des bords de fenêtre : forme concentrique alignée sur le bord de la fenêtre (desktop) ; capsule avec marge supplémentaire (mobile). |
| 6.5 | Capsule pour les **actions qui doivent ressortir**. En environnement dense (panneaux, inspecteurs, listes), rectangle arrondi — la capsule partout devient fatigante sur desktop. |
| 6.6 | Les vues sont **centrées mathématiquement** quand c'est pertinent, et subtilement décalées quand l'équilibre optique l'exige. |

---

## 7. Couleur et tinting

| # | Règle |
|---|---|
| 7.1 | **Jamais d'aplat opaque sur du verre.** Un fill solide casse le caractère visuel du matériau. |
| 7.2 | Le tint génère une **gamme de tons mappée sur la luminosité du contenu sous-jacent**, à la manière du verre coloré réel : teinte, luminosité et saturation varient selon ce qu'il y a derrière, sans dévier de la couleur voulue. |
| 7.3 | **Le tint ne sert qu'aux actions primaires.** Un élément teinté par écran, deux au maximum. Si tout est teinté, plus rien ne ressort. |
| 7.4 | La couleur de marque vit dans la **couche contenu**, pas dans la couche verre. |
| 7.5 | Un couple d'actions se traite : action secondaire = verre neutre, action primaire = verre teinté proéminent. |
| 7.6 | Ne jamais utiliser la couleur seule pour véhiculer une information — toujours doublée d'un symbole, d'un texte ou d'une forme. |

**Teinte de base du matériau :**

| Mode | Valeur |
|---|---|
| Clair | `rgba(255,255,255, 0.10 – 0.18)` |
| Sombre | `rgba(255,255,255, 0.06)` |

---

## 8. Typographie et iconographie

### 8.1 Règles typographiques

| # | Règle |
|---|---|
| 8.1 | Échelle iOS (en points) : 34 / 28 / 22 / 20 / **17 (body)** / 16 / 15 / 13 / 12 / 11 |
| 8.2 | **Minimum absolu : 11 pt.** Jamais en dessous, sauf mentions légales. |
| 8.3 | **Proscrire les graisses Ultralight, Thin et Light** — problèmes d'accessibilité. |
| 8.4 | Titres plus **gras et alignés à gauche** dans les moments clés (alertes, onboarding). |
| 8.5 | Interlignes alignés sur la grille (multiples de 8). |

### 8.2 ⚠️ Licences — point bloquant hors écosystème Apple

| Ressource | Statut hors plateformes Apple | Substitut |
|---|---|---|
| **SF Pro** | ❌ non redistribuable | **Inter** (SIL OFL) ou **Segoe UI Variable** (natif Win11) |
| **SF Symbols** | ❌ non redistribuable | **Lucide** (ISC) ou **Fluent System Icons** (MIT) |

Icônes : stroke **1,5–2 px** pour approcher le poids optique de SF Symbols. Faire correspondre la graisse du symbole à celle du texte adjacent.

### 8.3 Iconographie

- Les barres s'appuient davantage sur les **symboles que sur le texte** — mais si aucun symbole n'est évident (« Sélectionner », « Éditer »), le **label texte est toujours le meilleur choix**.
- Ne pas grouper symboles et texte dans une barre : ça se lit comme un seul bouton.
- Pour un groupe d'actions liées, utiliser le symbole **une seule fois** en tête de groupe et laisser le texte faire le reste.
- Mêmes symboles partout pour la même action — la répétition construit la familiarité.
- Sur du verre, préférer les symboles vectoriels aux images en couleur (ils s'adaptent à la vibrancy).

---

## 9. Espacement et cibles

| # | Règle |
|---|---|
| 9.1 | Grille **8 pt**, subdivisions à 4 pt. |
| 9.2 | Cible interactive minimale : **44 × 44 pt** (adapter au pointeur sur desktop : 32 × 32 minimum, 44 pour les actions fréquentes). |
| 9.3 | **Espacement externe ≥ espacement interne.** Si le padding interne dépasse l'écart entre les blocs, la mise en page paraît comprimée. |
| 9.4 | Padding indicatif : card 20–24 · ligne 16 · bouton 12 h / 8 v · badge 8 h / 4 v. |
| 9.5 | Barre encombrée = signal pour supprimer des actions ou les déplacer dans un menu « plus ». |
| 9.6 | Grouper les items de barre **par fonction et par fréquence**. |

---

## 10. Mouvement

| # | Règle |
|---|---|
| 10.1 | **Spring, jamais linéaire ni ease-in-out.** Un cubic-ease sur du verre fait « site web », pas « OS ». |
| 10.2 | Paramètres : réponse ≈ **0,35 s**, amortissement ≈ **0,8** pour les morphs ; réponse ≈ 0,15 s, amortissement ≈ 0,55 pour le feedback de press. |
| 10.3 | **Press** : `scale 1 → 0,97` + montée du highlight interne, 100–150 ms. |
| 10.4 | **Morphing plutôt que remplacement** : entre deux états d'un même contrôle, interpoler la forme. Le verre se déforme d'un contrôle vers l'autre en conservant le plan flottant unique. |
| 10.5 | Un menu **s'ouvre depuis le bouton qui l'a déclenché**, et reste ancré à sa source. Les feuilles et sheets partent de l'action, pas d'un bord d'écran arbitraire. |
| 10.6 | Une surface qui gagne en engagement (sheet tirée vers le haut) devient **plus opaque et grandit légèrement**. |
| 10.7 | Transitions de survol / focus : 120–150 ms, easing doux. |

---

## 11. Lisibilité et accessibilité — non négociable

| # | Règle |
|---|---|
| 11.1 | **Contraste ≥ 4,5:1** sur tout texte posé sur du verre, mesuré **après** flou, et testé sur le pire fond réel de l'app (image saturée, dégradé, mode sombre). |
| 11.2 | Les contrôles se posent sur un **matériau système**, jamais directement sur le contenu. |
| 11.3 | **Transparence réduite** → verre nettement plus givré, contenu davantage masqué. |
| 11.4 | **Contraste élevé** → éléments majoritairement noirs ou blancs, bordure contrastée visible. |
| 11.5 | **Mouvement réduit** → intensité des effets diminuée, propriétés élastiques désactivées. |
| 11.6 | **Fournir votre propre réglage d'opacité** dans les préférences. Apple y est venu après un an de critiques : d'abord un choix Clair / Teinté, puis un curseur continu allant de l'ultra-clair au totalement opaque. |
| 11.7 | Le mode dégradé doit être **beau**, pas cassé. Une partie non négligeable des utilisateurs ne verra que lui. |
| 11.8 | Tester systématiquement : clair, sombre, contraste élevé, transparence réduite, mouvement réduit, mise à l'échelle du texte au maximum. |

### Mapping des réglages système (Windows)

| Réglage Apple | Équivalent Windows / WPF |
|---|---|
| Reduce Transparency | `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency` = 0 |
| Increase Contrast | `SystemParameters.HighContrast` |
| Reduce Motion | `SystemParameters.ClientAreaAnimation` = false |

S'abonner à `SystemParameters.StaticPropertyChanged` et à `WM_SETTINGCHANGE` pour réagir à chaud.

---

## 12. Performance

| # | Règle |
|---|---|
| 12.1 | **3 à 4 surfaces de verre simultanées maximum** par écran. |
| 12.2 | **Jamais de verre dans une zone qui scrolle ou se virtualise**, ni dans des vues imbriquées, ni dans des listes. Composants statiques de haut niveau uniquement. |
| 12.3 | Rayon de flou plafonné — au-delà de ~40 px, coût élevé pour un gain nul. |
| 12.4 | Mise en cache du backdrop obligatoire ; invalidation throttlée (~30 Hz max), pas à chaque frame. |
| 12.5 | Échantillonnage bitmap en qualité basse pour le backdrop : invisible sous 14 px de flou, gain important. |
| 12.6 | Détection de capacité GPU au démarrage, avec chemin dégradé automatique. |

---

## 13. Spécificités WPF / .NET

### 13.1 Les trois niveaux

| Niveau | Technique | Portée |
|---|---|---|
| **A — Backdrop de fenêtre** | `DwmSetWindowAttribute` + `DWMWA_SYSTEMBACKDROP_TYPE` (38) : `DWMSBT_MAINWINDOW` (2) = Mica, `DWMSBT_TRANSIENTWINDOW` (3) = Acrylic. Windows 11 22621+. Coins : `DWMWA_WINDOW_CORNER_PREFERENCE` (33) → `DWMWCP_ROUND` (2) | floute le **bureau**, pas le contenu in-app |
| **B — Verre in-app** | `BitmapCacheBrush` de la couche contenu → `BlurEffect` → `ShaderEffect` HLSL, clippé en squircle. Viewbox recalculé via `TransformToVisual` | le vrai travail |
| **C — Fallback** | aplat translucide + bordure double | obligatoire |

### 13.2 Contraintes du shader

| Point | Détail |
|---|---|
| Modèle | **ps_2_0** recommandé (~64 instructions arithmétiques) |
| ps_3_0 | plus de marge mais **aucun rendu logiciel** — écran vide en RDP / VM / GPU absent |
| Compilation | `fxc.exe /T ps_2_0 /E main /Fo Shaders\liquidglass.ps Shaders\liquidglass.hlsl` |
| Build Action | **Resource** (ni Content, ni EmbeddedResource) |
| Pack URI | `pack://application:,,,/MonApp;component/Shaders/liquidglass.ps` |
| Publish single-file | fonctionne tel quel (les ressources WPF sont dans le `.g.resources` de l'assembly). Ne **jamais** dériver un chemin depuis `Assembly.Location` (vide en single-file). |

Garde-fou au démarrage :

```csharp
bool canGlass =
    (RenderCapability.Tier >> 16) >= 2 &&
    RenderCapability.IsPixelShaderVersionSupported(2, 0) &&
    !SystemParameters.HighContrast;
```

### 13.3 Autres points

| Point | Détail |
|---|---|
| Brush | `BitmapCacheBrush`, **pas** `VisualBrush` (le brush le plus coûteux de WPF, s'effondre dès qu'il anime). Si inévitable : `RenderOptions.SetCachingHint(brush, CachingHint.Cache)`. |
| Effets chaînés | Un seul `Effect` par élément → empiler deux `Border` (flou, puis shader). |
| Squircle | `PathGeometry` générée + mise en cache par (taille, rayon). Faire un `Freezable`. |
| Spring | `SpringEase : EasingFunctionBase`, oscillateur amorti. WPF n'a pas de spring natif. |
| Unités | 1 unité WPF = 1/96" ; 1 pt iOS ≈ 1,333 unité WPF à 100 % de mise à l'échelle. |
| .NET 9+ | `Application.ThemeMode` / `Window.ThemeMode` (expérimental, débloquer via `<NoWarn>$(NoWarn);WPF0001</NoWarn>`) appliquent le thème Fluent, la barre de titre sombre et les backdrops modernes — évite le P/Invoke du niveau A. À considérer : le support de .NET 8 se termine en novembre 2026. |
| Alternative | **WPF UI (lepoco/wpfui)** encapsule les backdrops DWM et désactive automatiquement l'effet en contraste élevé. |

---

## 14. Anti-patterns — la liste noire

- ❌ Verre sur des cards, listes, tableaux ou panneaux de contenu
- ❌ Verre empilé sur du verre
- ❌ Verre en fond plein écran
- ❌ Mélange Regular / Clear dans un même groupe
- ❌ Variante Clear sans couche d'assombrissement
- ❌ `CornerRadius` circulaire
- ❌ Rayons arbitraires ne respectant pas la concentricité
- ❌ Aplat de couleur opaque sur du verre
- ❌ Tint sur tous les éléments
- ❌ Fonds ou bordures custom ajoutés aux barres pour « donner du poids »
- ❌ Symboles et texte groupés dans le même conteneur de barre
- ❌ Apparition par fondu d'opacité
- ❌ Animations linéaires ou ease-in-out
- ❌ Flou > 20 px « pour faire joli »
- ❌ Verre dans un conteneur virtualisé ou scrollant
- ❌ Réglages d'accessibilité ignorés ou non testés
- ❌ Contraste vérifié uniquement sur un fond favorable

---

## 15. Checklist de revue

Avant de valider un écran :

**Structure**
- [ ] Aucun verre en dehors de la couche navigation
- [ ] Aucun verre superposé à du verre
- [ ] Une seule variante de matériau par groupe de contrôles
- [ ] Aucune intersection contenu / verre à l'état de repos

**Optique**
- [ ] Déformation présente sur les bords, centre net
- [ ] Flou ≤ 18 px, saturation rehaussée
- [ ] Highlight interne clair **et** liseré externe sombre
- [ ] Ombre renforcée au-dessus de texte
- [ ] Les grandes surfaces sont plus épaisses / opaques que les petites

**Géométrie**
- [ ] Tous les coins sont continus
- [ ] `rayon_interne = rayon_parent − padding` respecté partout
- [ ] Aucun coin pincé ni évasé sur les conteneurs imbriqués
- [ ] Cibles ≥ 44 pt (ou 32 px pointeur)
- [ ] Espacement externe ≥ interne

**Couleur**
- [ ] Aucun aplat opaque sur du verre
- [ ] ≤ 2 éléments teintés par écran
- [ ] Aucune information portée par la couleur seule

**Mouvement**
- [ ] Springs partout, aucun easing linéaire
- [ ] Press feedback présent (scale + highlight)
- [ ] Apparitions par modulation de réfraction, pas par opacité
- [ ] Les menus partent de leur bouton source

**Lisibilité**
- [ ] Contraste ≥ 4,5:1 mesuré après flou, sur le pire fond réel
- [ ] Séparation de bord de scroll active partout où une barre flotte
- [ ] Testé en clair, sombre, contraste élevé, transparence réduite, mouvement réduit
- [ ] Réglage d'opacité exposé à l'utilisateur

**Performance**
- [ ] ≤ 4 surfaces de verre par écran
- [ ] Aucun verre dans une zone scrollante
- [ ] Fallback testé sans GPU / en RDP, et visuellement acceptable

---

## 16. Ce qui a changé en juin 2026 (iOS 27)

À intégrer si vous visez le rendu Apple actuel :

1. **Diffusion améliorée** des contenus complexes derrière le matériau (meilleure lisibilité par défaut).
2. **Bord assombri** ajouté autour des éléments de verre — plus de profondeur et de séparation.
3. **Speculars plus lumineux**.
4. **Curseur de transparence** côté utilisateur, de l'ultra-clair au totalement teinté (remplace le choix binaire Clair / Teinté d'iOS 26.1).

---

## 17. Sources

- Apple — *Meet Liquid Glass*, WWDC25 session 219
- Apple — *Get to know the new design system*, WWDC25 session 356
- Apple — *Build a SwiftUI app with the new design*, WWDC25 session 323
- Apple — Human Interface Guidelines § Materials, § Icons, § Toolbars
- Apple — *Adopting Liquid Glass* (Technology Overviews)
- Apple — notes de version iOS 26.1 (option Clair / Teinté), WWDC26 (refinements iOS 27)
- Microsoft — `ShaderEffect` (System.Windows.Media.Effects), documentation .NET
- dotnet/wpf — *Using the Fluent theme* (backdrop via DWM)
