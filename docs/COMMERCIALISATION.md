# Commercialisation de VoxLocal — audit & conseils

> **Rôle de ce document.** Répondre à une seule question : *puis-je vendre VoxLocal, et à quelles conditions ?*
> Rédigé le **23/07/2026**. Ce n'est **pas** un avis juridique : je vérifie des faits (licences, prix, règles) et je conseille.
> Les points marqués **⚠️ à confirmer par un juriste** doivent être validés par un professionnel avant le lancement.
>
> **Convention de fiabilité utilisée dans tout le document :**
> - **✅ Vérifié** = lu directement sur la source officielle (page de licence, doc Microsoft, boutique du fournisseur).
> - **≈ Approximatif** = prix de revendeurs ou analyses tierces, qui bougent souvent.
> - **⚠️ À confirmer par un juriste** = question de droit, pas de simple fait.

---

## 🚦 Résumé exécutif — FEU VERT / ORANGE / ROUGE

**Verdict global : 🟢 FEU VERT. Vous pouvez vendre VoxLocal.** Aucune brique logicielle (le modèle d'IA, le détecteur de parole, les bibliothèques, le runtime .NET) n'interdit l'usage commercial. **Il n'y a aucun NO-GO.** Les seules contraintes sont des formalités faisables (un fichier d'attributions, un certificat de signature, des documents de vente).

| Sujet | Feu | En une ligne |
|---|---|---|
| **1. Licences (le point bloquant)** | 🟢 **VERT** | Tout est commercialement utilisable. Seule obligation : joindre un fichier d'attributions. |
| **2. Signature de code** | 🟠 **ORANGE** | Quasi indispensable (sinon « Éditeur inconnu »). ~150 €/an chez Certum. Avertissement Windows persistant au début, inévitable. |
| **3. Distribution & paiement** | 🟢 **VERT** | Une plateforme « Merchant of Record » (Paddle/Gumroad) encaisse **et gère toute la TVA** à votre place. |
| **4. Clés de licence anti-partage** | 🟢 **VERT** | Optionnel. Solution gratuite et 100 % hors ligne existante (clé signée). Ne pas sur-investir. |
| **5. Juridique minimum** | 🟠 **ORANGE** | CGV + CLUF + rétractation à rédiger ; statut micro-entrepreneur à créer. Votre atout : app hors ligne = quasi zéro donnée personnelle traitée. |

### 🎯 Les 3 actions prioritaires (dans l'ordre)

1. **Créer le fichier d'attributions `THIRD-PARTY-NOTICES.txt`** et l'inclure dans l'installeur + un écran « À propos / Crédits » dans l'app. C'est **gratuit, obligatoire et rapide** — c'est la seule vraie condition légale à remplir côté licences (détail au §1.5). À faire **avant la première vente**.
2. **Acheter un certificat de signature de code Certum « Standard » à votre nom de personne physique** (~139–209 €/an) et signer l'installeur. Sans ça, chaque utilisateur voit « Windows a protégé votre PC / Éditeur inconnu » (§2).
3. **Choisir une plateforme de paiement « Merchant of Record »** (recommandé : **Paddle**, sinon **Gumroad** pour lancer tout de suite) pour qu'elle encaisse et gère la TVA à votre place ; puis **créer votre micro-entreprise** et **rédiger CGV + CLUF + clause de rétractation** (§3 et §5).

---

# 1) LICENCES — le point bloquant (verdict : 🟢 GO)

**Méthode.** J'ai lu l'URL de téléchargement réelle dans le code
([`Services/ModelDownloader.cs`](../Services/ModelDownloader.cs)) : le modèle et le VAD viennent des *releases* GitHub
de **k2-fsa/sherpa-onnx** (tag `asr-models`). J'ai ensuite lu la licence réelle de chaque composant sur sa source officielle.

> ⚠️ **Important :** l'installeur (~505 Mo, voir `CLAUDE.md` / `BUILD.md`) **embarque** le modèle et le VAD dans `installer/payload/models/`. Vous n'êtes donc pas seulement *utilisateur* de ces fichiers : vous les **redistribuez**. Les obligations d'attribution ci-dessous s'appliquent donc pleinement à votre installeur.

## 1.a — Le MODÈLE : Parakeet TDT 0.6B v3

| | |
|---|---|
| **Origine** | Modèle **NVIDIA NeMo** `parakeet-tdt-0.6b-v3`, redistribué en version quantifiée **int8** par k2-fsa/sherpa-onnx. |
| **Licence** | **CC-BY-4.0** (Creative Commons Attribution 4.0). ✅ Vérifié |
| **Usage commercial ?** | **✅ OUI.** La fiche du modèle indique : *« GOVERNING TERMS: Use of this model is governed by the CC-BY-4.0 license »* et *« ready for commercial/non-commercial use »*. |
| **Condition** | **Attribution obligatoire** : créditer l'auteur (NVIDIA), nommer la licence (CC-BY-4.0) avec un lien, et **indiquer que des modifications ont été faites** (la conversion int8 par k2-fsa est une modification au sens de CC-BY). |

- Fiche du modèle (licence) : https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3
- Texte de la licence CC-BY-4.0 : https://creativecommons.org/licenses/by/4.0/

> ⚠️ **Deux réflexes avant lancement :** (1) une licence de modèle peut changer d'une version à l'autre — **revérifiez la fiche Hugging Face le jour du lancement** ; (2) CC-BY-4.0 est vérifié comme un **fait**, mais dire « je respecte l'attribution » relève de la conformité — si vous avez un doute sur la formulation exacte, faites relire l'attribution par un juriste (peu coûteux).

## 1.b — Le VAD (détecteur de parole) : `silero_vad.onnx`

| | |
|---|---|
| **Licence** | **MIT**. ✅ Vérifié (fichier LICENSE lu directement) |
| **Copyright** | `Copyright (c) 2020-present Silero Team` |
| **Usage commercial ?** | **✅ OUI**, sans restriction. Le dépôt insiste : *« zero strings attached — no telemetry, no keys, no registration »*. |
| **Condition** | Inclure la mention de copyright + le texte de licence MIT dans votre distribution. |

- Dépôt et licence : https://github.com/snakers4/silero-vad
- Fichier LICENSE : https://github.com/snakers4/silero-vad/blob/master/LICENSE

## 1.c — Les dépendances NuGet + le runtime .NET

| Composant | Version | Licence | Commercial ? | Obligation |
|---|---|---|---|---|
| **sherpa-onnx** (`org.k2fsa.sherpa.onnx`) | 1.13.4 | **Apache-2.0** ✅ | ✅ OUI | Inclure le texte Apache-2.0 + le fichier NOTICE s'il existe ; conserver les mentions. |
| **ONNX Runtime** *(embarqué par sherpa-onnx dans les DLL natives)* | (transitif) | **MIT** ✅ | ✅ OUI | Mention copyright + licence MIT (Microsoft). |
| **NAudio** | 2.2.1 | **MIT** ✅ | ✅ OUI | Mention copyright + licence. |
| **H.NotifyIcon.Wpf** | 2.1.3 | **MIT** ✅ | ✅ OUI | Mention copyright + licence. |
| **SharpZipLib** | 1.4.2 | **MIT** ✅ | ✅ OUI | Mention copyright + licence. *(N.B. : les vieilles versions étaient GPL ; la 1.4.2 est bien passée sous MIT.)* |
| **Runtime .NET 8** *(publié en self-contained, embarqué dans l'exe)* | 8.x | **MIT / gratuit** ✅ | ✅ OUI | Aucune. Redistribution libre, pas de royalties. |

- sherpa-onnx (Apache-2.0) : https://github.com/k2-fsa/sherpa-onnx
- ONNX Runtime (MIT) : https://github.com/microsoft/onnxruntime
- NAudio (MIT) : https://github.com/naudio/NAudio
- H.NotifyIcon (MIT) : https://github.com/HavenDV/H.NotifyIcon
- SharpZipLib (MIT) : https://github.com/icsharpcode/SharpZipLib
- .NET est gratuit pour un usage commercial (Microsoft) : https://dotnet.microsoft.com/en-us/platform/free

> **Bonne nouvelle sur les licences MIT/Apache :** ce sont des licences dites « permissives ». Elles n'imposent **PAS** d'ouvrir votre code, ni de partager vos revenus, ni de publier vos sources. La seule obligation est de **reproduire les mentions de copyright et le texte de licence** dans un fichier joint. Aucune (« copyleft » type GPL) ne vous contamine ici.

## 1.d — Conclusion : 🟢 GO

**Rien ne vous empêche de vendre VoxLocal.** Toutes les briques sont commercialement utilisables. Il n'y a **aucun composant sous licence non-commerciale ni copyleft contaminant**.

## 1.e — La LISTE des obligations à respecter (si GO — et c'est GO)

Une seule vraie tâche : **produire un fichier d'attributions et le joindre partout où vous distribuez le logiciel.**

1. **Créez un fichier `THIRD-PARTY-NOTICES.txt`** (ou `CREDITS.txt`) contenant, pour chaque composant :
   - son nom + sa licence,
   - le **texte intégral** de la licence (MIT, Apache-2.0, CC-BY-4.0),
   - la mention de copyright d'origine.
2. **Attribution spécifique du modèle** (exigence CC-BY-4.0) — texte type à inclure :
   > *« VoxLocal utilise le modèle Parakeet TDT 0.6B v3 de NVIDIA, distribué sous licence Creative Commons Attribution 4.0 (CC BY 4.0), https://creativecommons.org/licenses/by/4.0/. Version quantifiée int8 par le projet k2-fsa/sherpa-onnx. Des modifications (quantification) ont été apportées au modèle original. »*
3. **Joignez ce fichier à l'installeur** (Inno Setup : une entrée `[Files]` + éventuellement l'afficher pendant l'installation) et **ajoutez un écran « À propos / Crédits »** dans l'app renvoyant à ces mentions.
4. **Apache-2.0 (sherpa-onnx)** : si le paquet contient un fichier `NOTICE`, reproduisez-en le contenu dans vos attributions.

C'est tout. Coût : 0 €. Effort : une petite heure. **C'est la condition n° 1 avant de vendre.**

---

# 2) SIGNATURE DE CODE (« code signing ») — 🟠 ORANGE

## 2.1 — Pourquoi c'est quasi obligatoire

Quand un utilisateur télécharge et lance `VoxLocal-Setup.exe`, Windows le soumet à **Microsoft Defender SmartScreen**, qui regarde deux choses : la **réputation de l'éditeur** (le fichier est-il signé, le certificat connu ?) et la **réputation du fichier** (ce binaire précis a-t-il déjà été téléchargé sans souci ?).

- **Non signé** → écran bleu **« Windows a protégé votre PC / Éditeur inconnu »**. L'utilisateur doit cliquer « Informations complémentaires » → « Exécuter quand même ». Sur beaucoup de postes d'entreprise, c'est carrément **bloqué**. Effet direct sur vos ventes : perte de confiance, abandons. ✅ Vérifié (Microsoft Learn)
- **Signé (OV ou EV)** → votre **nom d'éditeur vérifié** s'affiche, et la signature alimente une réputation qui se **cumule** de version en version.

## 2.2 — Le point le plus important à connaître en 2026

**⚠️ L'EV ne « débloque » plus SmartScreen instantanément.** Microsoft l'écrit désormais noir sur blanc (doc mise à jour en 2026) :

> *« Les certificats EV ne contournent plus SmartScreen. […] Payer un supplément pour de l'EV dans le seul but d'éviter les avertissements ne se justifie plus. »* ✅ Vérifié

Conséquence : **OV et EV sont désormais logés à la même enseigne.** Dans les deux cas, **attendez-vous à voir l'avertissement SmartScreen sur vos toutes premières versions**, le temps que la réputation se construise (« plusieurs semaines et des centaines d'installations propres », dixit Microsoft — sans seuil précis). Il **n'existe aucun moyen** d'accélérer pour un logiciel grand public. → **Donc : prenez un OV, pas un EV.** L'EV coûte plus cher sans bénéfice pour votre cas.

## 2.3 — Depuis juin 2023 : plus de simple fichier `.pfx`

Le **CA/Browser Forum** impose depuis le 1ᵉʳ juin 2023 que **tous** les certificats de signature (OV **et** EV) aient leur clé privée dans un **module matériel** (token USB FIPS 140-2 niveau 2, ou HSM cloud). ✅ Vérifié. On ne reçoit donc plus un `.pfx` par e-mail : soit un **token USB physique**, soit une **signature dans le cloud**.
À anticiper aussi : depuis février 2026, la durée de vie max d'un certificat tombe à **~460 jours (≈ 1 an)**.

## 2.4 — Individu ou société ? (votre cas : solo, France)

**Oui, on peut signer en tant que personne physique**, mais toutes les autorités (CA) ne l'acceptent pas. La référence pour un solo européen est **Certum** (CA polonaise, donc UE) :

| Produit Certum | Prix | Pour vous ? |
|---|---|---|
| **Open Source Code Signing** | ~49–69 € | ❌ **NON — piège.** Réservé à un usage **non commercial** ; **révoqué** si vous signez un logiciel vendu. Affiche « Open Source Developer » comme éditeur. |
| **Standard Code Signing** (émis à une personne physique) | **~139–209 €/an** | ✅ **OUI — c'est celui-ci.** Émis à votre nom, utilisable commercialement, token ou cloud au choix. |

✅ Vérifié (boutique Certum). Documents demandés à un particulier : justificatif de domicile + photos de vous avec votre pièce d'identité.

## 2.5 — Prix 2026 et fournisseurs

Repères donnés par **Microsoft elle-même** : **OV ≈ 150–300 $/an**, **EV ≈ 400 $+/an**. ✅ Vérifié

| Fournisseur | OV (à partir de) | Stockage | Note |
|---|---|---|---|
| **Certum** | Standard **~139–209 €** | carte cryptoCERTUM ou cloud | ✅ Accepte les personnes physiques UE — **recommandé** |
| **Sectigo / Comodo** | ≈ 219 $/an | token USB, HSM, cloud | ≈ Approximatif (revendeurs) |
| **DigiCert** | ≈ 400 $/an | token USB, HSM, KeyLocker | ≈ Approximatif, plutôt haut de gamme |

**L'option la moins chère du marché — mais fermée pour vous : Azure Trusted Signing (~9,99 $/mois).**
✅ Vérifié : réservé soit aux **personnes physiques US/Canada uniquement**, soit aux **sociétés existant depuis ≥ 3 ans** (aucune dérogation). Une micro-entreprise française récente = personne physique non éligible. **→ Ne comptez pas dessus ; Certum reste votre meilleure voie.**

## 2.6 — Étapes concrètes pour signer votre installeur Inno Setup

1. **Outil** : `signtool.exe` (fourni avec le **Windows SDK**, sous `…\Windows Kits\10\bin\<version>\x64\`).
2. **Commande type** (à adapter au token/cloud Certum) :
   ```
   signtool sign /fd sha256 /a /tr http://timestamp.digicert.com /td sha256 "VoxLocal-Setup.exe"
   ```
3. **L'horodatage (`/tr` + `/td`) est INDISPENSABLE.** ✅ Vérifié : sans lui, **le jour où le certificat expire, toutes vos signatures deviennent invalides** (y compris sur les versions déjà distribuées). Avec horodatage, un exe signé aujourd'hui reste valide après expiration. Serveurs gratuits : `timestamp.digicert.com`, `timestamp.sectigo.com`.
4. **Faire signer par Inno Setup lui-même** via la directive `SignTool` (section `[Setup]`) — cela signe l'installeur **et** le désinstalleur (`SignedUninstaller=yes`) — et **le drapeau `sign`** sur l'entrée `[Files]` de `VoxLocal.exe` pour signer aussi le binaire interne. ✅ Vérifié (doc officielle Inno Setup).

**Règle d'or :** signez **chaque version avec la même identité**, **horodatez toujours**, et acceptez l'avertissement des débuts (la réputation se construit).

### Sources — §2
- SmartScreen (réputation) — Microsoft Learn : https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation
- Options de signature (EV ne contourne plus SmartScreen) — Microsoft Learn : https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options
- Exigence stockage matériel (CA/Browser Forum) — Entrust : https://www.entrust.com/blog/2022/09/ca-browser-forum-updates-requirements-for-code-signing-certificate-private-keys
- Boutique Certum (prix Open Source / Standard / EV) : https://shop.certum.eu/code-signing.html
- Certum — documents requis + révocation si usage commercial de l'Open Source : https://support.certum.eu/en/code-signing-required-documents/
- Azure Trusted Signing — tarif : https://azure.microsoft.com/en-gb/pricing/details/trusted-signing/
- Azure Trusted Signing — éligibilité (individus US/Canada ; sociétés ≥ 3 ans) : https://learn.microsoft.com/en-us/answers/questions/2261318/is-there-any-exception-process-for-the-azure-trust
- Inno Setup — directive `SignTool` : https://jrsoftware.org/ishelp/topic_setup_signtool.htm
- DigiCert — pourquoi l'horodatage est indispensable : https://www.digicert.com/blog/best-practices-timestamping

---

# 3) DISTRIBUTION & PAIEMENT — 🟢 VERT

## 3.1 — Le concept décisif : « Merchant of Record » (MoR)

C'est **le** critère pour un solo qui ne veut pas de paperasse fiscale.

- **Plateforme MoR** (Paddle, Gumroad, Lemon Squeezy) : elle devient **légalement le vendeur** face à votre client. C'est **elle** qui calcule, collecte et reverse la **TVA dans les 27 pays de l'UE + le reste du monde**. Vous, vous recevez un **virement net** et vous déclarez juste ce revenu comme chiffre d'affaires en France. **Aucune déclaration de TVA transfrontalière à faire.**
- **Simple processeur de paiement** (Stripe brut, PayPal brut) : **vous** êtes le vendeur légal → **vous** gérez la TVA du pays de chaque acheteur via le guichet unique **OSS**. Beaucoup plus de travail.

**→ Pour vous, un MoR est quasi obligatoire.** ✅ Vérifié (concept) — https://fourthwall.com/blog/what-is-a-merchant-of-record-a-deep-dive-into-sales-tax-management-for-creators

## 3.2 — Comparatif des 4 options

| | Commission | Qui gère la TVA | Effort setup | Clés de licence | Solo EU ? |
|---|---|---|---|---|---|
| **Paddle** | **5 % + 0,50 $** | ✅ MoR mondial | 🟠 Élevé (validation de compte + site web exigé) | ⚠️ Pas natif (via webhook / outil tiers) | ✅ Oui, orienté logiciel |
| **Gumroad** | **10 % à plat** | ✅ MoR (depuis 01/2025) | 🟢 Le plus simple | ✅ Natif | ✅ Oui, lancement immédiat |
| **Lemon Squeezy** | 5 % + 0,50 $ | ✅ MoR | 🟢 Faible | ✅ Natif | ⚠️ Racheté par Stripe (avenir incertain) |
| **Microsoft Store** | **0 %** (votre paiement) ou **15 %** (paiement MS) | 🟠 Partiel selon pays | 🔴 Lourd (packaging + certification) | Gérée par le Store | Complément, pas principal |

Notes vérifiées :
- **Paddle** exige un vrai site (pages CGU/confidentialité/remboursement) et passe votre domaine en revue ; des devs rapportent plusieurs refus avant approbation. Pas de génération de clés native → à faire via webhook.
- **Gumroad** est passé **MoR le 1ᵉʳ janvier 2025** : il gère désormais la TVA UE à votre place. Le plus rapide à lancer, mais 10 % (le double de Paddle).
- **Lemon Squeezy** = techniquement idéal (MoR + clés natives + 5 %) **mais racheté par Stripe (07/2024)** et en migration vers « Stripe Managed Payments » → incertitude, à vérifier au moment de vous inscrire.
- **Microsoft Store** : inscription développeur **gratuite** pour les individus depuis 09/2025 ; bon canal de **découverte**, mais si vous gardez 100 % (votre propre paiement) **vous redevenez responsable de la TVA**, et il faut packager + passer la certification (votre installeur de ~505 Mo avec le modèle peut compliquer).

## 3.3 — Recommandation

- **Choix principal : 🥇 Paddle.** Le meilleur rapport coût/sérieux pour vendre du logiciel : MoR mondial, **5 % + 0,50 $** (moitié moins cher que Gumroad), image « pro ». Prix à payer : monter une petite page web et passer leur validation (1–2 jours).
- **Si vous voulez vendre dès ce soir sans rien configurer : 🥈 Gumroad.** MoR, clés de licence natives, zéro friction. Vous payez ce confort 10 % au lieu de 5 %.
- **Microsoft Store : en complément** (visibilité + inscription gratuite), pas comme caisse principale.

### Sources — §3
- Paddle — tarifs & MoR : https://www.paddle.com/pricing
- Paddle — validation de domaine : https://www.paddle.com/help/start/account-verification/what-is-domain-verification
- Gumroad — devient MoR (01/01/2025) : https://gumroad.gumroad.com/p/gumroad-is-becoming-a-merchant-of-record-more-updates
- Gumroad — TVA : https://gumroad.com/help/article/10-dealing-with-vat
- Lemon Squeezy — rachat par Stripe : https://www.lemonsqueezy.com/blog/stripe-acquires-lemon-squeezy
- Microsoft Store — partage de revenus (100 %/15 %) : https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/why-distribute-through-store
- Microsoft Store — inscription gratuite individus (09/2025) : https://blogs.windows.com/windowsdeveloper/2025/09/10/free-developer-registration-for-individual-developers-on-microsoft-store/
- Microsoft — responsabilité fiscale selon pays : https://learn.microsoft.com/en-us/partner-center/marketplace-offers/tax-information-for-commercial-marketplace

---

# 4) CLÉS DE LICENCE (anti-partage) — 🟢 VERT (optionnel)

**À garder en tête tout du long :** aucun système ne résiste à un attaquant déterminé qui décompile un `.exe` .NET. L'objectif réaliste est de **décourager le partage occasionnel « entre potes »**, pas de faire un DRM inviolable. Pour un premier produit, votre vrai risque n'est pas le piratage, c'est l'**obscurité** (personne ne connaît le produit).

## 4.1 — Les approches possibles

| Approche | Principe | Pour vous |
|---|---|---|
| **a. Clé signée hors ligne** ⭐ | Vous signez une clé/fichier avec votre **clé privée** ; l'app la valide localement avec la **clé publique** embarquée. **Aucune connexion.** | ✅ **Idéale** : 100 % compatible avec votre promesse « hors ligne ». |
| **b. Activation en ligne unique** | À la 1ʳᵉ activation, l'app contacte un serveur pour lier la clé à la machine. | ⚠️ **Trahit la promesse** « aucune donnée envoyée » — à éviter pour votre cœur de cible (utilisateurs soucieux de vie privée). |
| **c. Simple numéro de série** | Vérification basique du format. | Peu d'intérêt : même effort que (a) pour bien moins de solidité. |
| **d. Aucun DRM (honor system)** | On fait confiance. | Défendable pour un petit outil, mais prive d'une clé nominative par acheteur (support, mises à jour). |

## 4.2 — Solution recommandée

**Clé signée hors ligne (a) + génération déléguée à votre plateforme de paiement, en acceptant qu'un déterminé puisse cracker.**

Concrètement :
1. **Génération/validation locale** avec la bibliothèque **`Standard.Licensing`** (open source, **gratuite**, .NET) : elle crée une paire de clés, signe la licence (ECDSA), y met une date d'expiration/des options, et la vérifie côté app **sans aucun serveur**. Respecte à la lettre « aucune connexion, aucune donnée envoyée ».
2. **Laissez la plateforme de paiement générer et envoyer la clé** (Gumroad et Lemon Squeezy le font nativement ; Paddle via webhook). Vous ne codez que la **vérification** côté app.
3. **Liez la clé à la machine** (empreinte matérielle stockée dans la licence signée) : c'est ce qui coupe réellement le partage sur 30 postes, **tout en restant local**.
4. **Obfuscation légère** seulement (un obfuscateur .NET basique), sans y passer des jours.

**À éviter :** l'activation en ligne obligatoire (casse votre argument phare) ; les services à 99–699 $/mois (**Cryptolens, renommé Devolens, est passé à ~199 €/mois** ; **LicenseSpring ~99 $/mois**) — hors de proportion pour un premier produit. **Keygen** commence à ~49 $/mois (avec une édition self-host gratuite, mais qui réintroduit un serveur à maintenir).

### Sources — §4
- Modèle de licence hors ligne — Keygen : https://keygen.sh/docs/choosing-a-licensing-model/offline-licenses/
- `Standard.Licensing` (licences signées, gratuit, C#) : https://jonathancrozier.com/blog/generating-secure-signed-licenses-using-c-sharp-and-standard-licensing
- Lemon Squeezy — API de clés de licence : https://docs.lemonsqueezy.com/api/license-api
- Gumroad — clés de licence + vérification API : https://gumroad.com/help/article/76-license-keys
- Cryptolens → Devolens, tarifs 2026 : https://devolens.com/pricing
- Perspective indé sur le DRM (guerre perdue) : https://www.gamedeveloper.com/business/drm-and-the-lost-war-against-piracy

---

# 5) JURIDIQUE MINIMUM — 🟠 ORANGE

> ⚠️ **Toute cette section est à confirmer par un juriste.** Ce sont des questions de droit, pas de simples faits vérifiables. Bonne nouvelle : une plateforme MoR (§3) prend en charge une grande partie du volet consommateur (facturation, TVA, parfois modèles de conditions).

## 5.1 — Les documents à prévoir

| Document | À quoi ça sert | ⚠️ |
|---|---|---|
| **CLUF / EULA** (contrat de licence utilisateur) | Définit ce que l'utilisateur a le droit de faire avec le logiciel (licence d'usage, pas de revente, limitation de garantie/responsabilité). | À rédiger |
| **CGV** (Conditions Générales de Vente) | Obligatoires pour vendre à des consommateurs (prix, paiement, livraison, rétractation, garanties). | À rédiger |
| **Mentions légales** | Obligatoires sur un site marchand en France (identité du vendeur, contact). | À rédiger |
| **Politique de confidentialité** | Requise dès qu'un site collecte des données (e-mail, paiement). | À rédiger (allégée, voir 5.3) |
| **Clause de rétractation + renonciation** | Voir 5.2 — critique pour un logiciel téléchargeable. | À rédiger |

## 5.2 — Le droit de rétractation (14 jours) et son exception pour le logiciel

Dans l'UE, un consommateur a **14 jours pour se rétracter** sans motif (Directive 2011/83/UE). **MAIS** pour un **contenu numérique téléchargé**, il existe une **exception clé** : si le client **consent expressément** au démarrage immédiat du téléchargement **et reconnaît perdre son droit de rétractation**, vous n'êtes pas obligé de rembourser après téléchargement. ✅ Vérifié (principe)

**Action concrète :** au moment de l'achat, ajoutez une **case à cocher** du type *« J'accepte que le téléchargement démarre immédiatement et je renonce à mon droit de rétractation de 14 jours. »* Sans cette case, un client peut réclamer un remboursement pendant 14 jours après l'achat. ⚠️ *La formulation exacte est à valider par un juriste.*
- Résumé officiel EUR-Lex : https://eur-lex.europa.eu/EN/legal-content/summary/consumer-information-right-of-withdrawal-and-other-consumer-rights.html

## 5.3 — Votre atout : transcription 100 % hors ligne

C'est un **avantage juridique ET commercial** à mettre en avant :
- **Aucun traitement de données côté serveur** : la voix, l'audio et le texte transcrit **ne quittent jamais la machine** (le code n'écrit même pas l'audio sur disque, et le journal ne contient jamais de texte transcrit — cf. `CLAUDE.md`). Vous n'êtes donc **pas** responsable de traitement RGPD sur le contenu des utilisateurs : il n'y a rien à sécuriser côté serveur, rien à notifier en cas de fuite, rien à faire supprimer.
- Votre politique de confidentialité peut donc être **courte et honnête** : les seules données personnelles qui existent (e-mail, paiement) sont **traitées par la plateforme de paiement**, pas par vous ni par l'app.
- **Argument marketing fort** : « Votre voix ne quitte jamais votre PC. » — à afficher clairement sur la page de vente. C'est votre différenciateur face à Superwhisper & co.

> ⚠️ **Depuis le lot 17 (v1.2.0), ne plus écrire « aucune donnée envoyée » sans nuance.**
> La **retouche IA** (§7.12) envoie le texte d'une bulle et l'instruction dictée à l'API
> Anthropic. Elle est **désactivée par défaut**, invisible tant qu'aucune clé n'est
> renseignée, et n'émet rien sans un clic explicite — mais la formule absolue devient
> fausse, et une promesse commerciale fausse est un risque juridique, pas seulement une
> imprécision.
>
> **Formulation à retenir** : « La **transcription** est 100 % hors ligne : votre voix ne
> quitte jamais votre PC. La retouche par IA est **optionnelle**, désactivée par défaut,
> et n'envoie du texte que lorsque vous le demandez — avec **votre** clé Anthropic. »
>
> Deux conséquences pratiques :
> - **RGPD** : le raisonnement ci-dessus tient toujours pour le cœur du produit. Pour la
>   retouche, c'est **l'utilisateur** qui contracte avec Anthropic via sa propre clé —
>   vous ne traitez ni ne stockez ce contenu. À mentionner en une phrase dans la
>   politique de confidentialité, sans en faire un chapitre.
> - **Commercial** : c'est le même compromis que Superwhisper (transcription locale +
>   retouche cloud optionnelle). Le différenciateur n'est donc plus « pas de cloud du
>   tout » mais « **le cloud seulement si vous le demandez, et sur votre compte** » —
>   ce qui reste un argument fort, et vérifiable.

## 5.4 — Le statut pour vendre (France)

⚠️ **À confirmer (fiscal/juridique) :** pour **encaisser des revenus** et **facturer** légalement en France, il vous faut un statut. Le plus simple pour démarrer est la **micro-entreprise (auto-entrepreneur)** : création en ligne rapide, comptabilité allégée, cotisations proportionnelles au chiffre d'affaires. Notez qu'une micro-entreprise reste une **personne physique** (c'est pourquoi Azure Trusted Signing reste fermé — §2.5) et que le certificat Certum « Standard » à votre nom convient parfaitement. **Faites valider le choix du statut par un expert-comptable** (une consultation suffit).

### Sources — §5
- Droit de rétractation & contenu numérique — EUR-Lex : https://eur-lex.europa.eu/EN/legal-content/summary/consumer-information-right-of-withdrawal-and-other-consumer-rights.html
- Guide « right of withdrawal » (contexte, non contraignant) — iubenda : https://www.iubenda.com/en/blog/understanding-the-right-of-withdrawal-in-the-eu-a-guide-for-online-businesses/

---

# Annexe — Récapitulatif « vérifié vs à confirmer »

| Affirmation | Statut |
|---|---|
| Modèle Parakeet TDT 0.6B v3 = CC-BY-4.0, commercial OK | ✅ Vérifié (fiche HF) |
| Silero VAD = MIT | ✅ Vérifié (LICENSE) |
| sherpa-onnx = Apache-2.0 ; NAudio/H.NotifyIcon/SharpZipLib = MIT ; .NET 8 = gratuit | ✅ Vérifié |
| EV ne contourne plus SmartScreen ; OV suffisant | ✅ Vérifié (Microsoft) |
| Stockage matériel obligatoire depuis 06/2023 | ✅ Vérifié (CA/B Forum) |
| Certum Standard émis à personne physique, usage commercial OK ~139–209 € | ✅ Vérifié (boutique Certum) |
| Certum Open Source = révoqué si commercial | ✅ Vérifié |
| Azure Trusted Signing fermé aux personnes physiques FR | ✅ Vérifié (Microsoft) |
| Paddle/Gumroad/Lemon Squeezy = MoR (gèrent la TVA) | ✅ Vérifié |
| Commissions : Paddle 5 %+0,50 $, Gumroad 10 %, MS Store 0/15 % | ✅ (officiel) / ≈ (revendeurs) |
| Prix OV ~150–300 $/an | ✅ (repère Microsoft) / ≈ (revendeurs) |
| `Standard.Licensing` gratuit et 100 % offline | ✅ Vérifié |
| Exception de rétractation pour contenu numérique (case à cocher) | ✅ Principe vérifié / ⚠️ formulation à valider par juriste |
| Documents CGV/CLUF/mentions légales/confidentialité | ⚠️ À rédiger + valider par juriste |
| Statut micro-entreprise pour vendre en France | ⚠️ À confirmer (expert-comptable) |

*Fin du rapport. Aucun code n'a été modifié, rien n'a été acheté ni signé — ce document est un audit et un ensemble de conseils.*
