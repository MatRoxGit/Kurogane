# Kurogane

Personnalisation visuelle de Windows 11, entièrement réversible.

Kurogane applique un thème décrit dans un fichier JSON — mode sombre, couleur
d'accent, fond d'écran, icônes du shell, barre des tâches et menu Démarrer.

Il s'installe et se retire en un bouton : la désinstallation arrête ce qui
tourne, défait toutes les clés posées depuis le premier jour, et supprime
ses fichiers.

**L'application d'un thème ne touche à aucun fichier système** : uniquement des
clés de registre et des `desktop.ini`. Une commande distincte, qui n'est
appelée par aucun module de thème et exige une double autorisation explicite,
peut remplacer des icônes à l'intérieur d'un binaire du shell — voir *Niveau 3*
plus bas.

> `Kurogane` (黒鉄, « fer noir ») est un nom de travail. Le thème livré,
> *Obsidian*, est une création originale : il ne reprend ni le nom, ni le logo,
> ni les éléments graphiques d'une œuvre existante.

## Aperçu

![L'explorateur Kurogane](docs/apercu-explorateur.png)

![Le bureau sous le thème Obsidian](docs/apercu-bureau.png)

La barre Kurogane, en détail :

![La barre Kurogane](docs/apercu-barre.png)

De gauche à droite : le module système, la console de lancement, les
épinglés du thème, les fenêtres ouvertes, les jauges processeur et mémoire,
l'horloge.

## Le principe

**La simulation est le mode par défaut.** Sans `--commit`, rien n'est jamais
écrit — l'outil lit l'état actuel, affiche exactement ce qu'il changerait, et
s'arrête là.

Trois garanties, dans cet ordre :

1. **Lire avant d'écrire.** Chaque modification capture la valeur d'origine,
   y compris le cas « la valeur n'existait pas » — qui se restaure par une
   suppression, pas par l'écriture d'un zéro.
2. **Point de restauration write-ahead.** L'état d'origine complet est écrit
   sur disque *avant* la première modification. Une coupure en cours de route
   laisse donc un point de restauration exploitable.
3. **Retour arrière automatique.** Si une écriture échoue, les précédentes sont
   défaites dans l'ordre inverse avant que l'outil ne rende la main.

## Compiler

```
build.cmd
```

Deux exécutables sortent dans `dist\` :

| | Sous-système | Pour quoi |
| --- | --- | --- |
| `kurogane.exe` | console | toutes les commandes ; PowerShell attend sa fin |
| `kuroganew.exe` | graphique | ce que le shell lance lui-même |

**Pourquoi deux.** Windows crée et affiche une console pour tout processus
console lancé sans terminal — avant que notre code démarre, donc impossible
à devancer de l'intérieur. Un double-clic sur un dossier faisait apparaître
un terminal noir à côté de l'explorateur. Le sous-système se décide à la
compilation : le seul remède est de ne pas en être un. C'est la séparation
que Python retient entre `python.exe` et `pythonw.exe`.

Les deux viennent du **même** `.csproj` — MSBuild accepte de surcharger
`OutputType` et `AssemblyName` en ligne de commande. Un second projet aurait
dupliqué les sources et les liaisons XAML pour rien.

Le script vide le dossier intermédiaire entre les deux publications. Le
déplacer plutôt que le vider avait paru plus propre et s'est révélé faux :
le SDK n'exclut des sources que le dossier intermédiaire qu'on lui
**déclare**, donc pointer ailleurs fait rentrer `obj\` dans les sources et
chaque membre XAML se retrouve défini deux fois.

Publication manuelle, si besoin d'un seul des deux :

```
dotnet publish src\Kurogane\Kurogane.csproj -c Release -r win-x64 ^
    --self-contained true -p:PublishSingleFile=true -o dist
```

Déploiement : copier les deux `.exe` à côté de `themes\` et `assets\`.

### Les usings implicites ne valent pas ici

`ImplicitUsings` est activé dans le `.csproj`, mais le projet temporaire
que WPF génère pour compiler le XAML — `Kurogane_xxxx_wpftmp` — n'en
hérite pas. Un fichier qui s'appuie sur eux compile dans l'éditeur et
échoue à la publication, avec une erreur qui désigne un projet dont le nom
n'existe nulle part.

**Chaque fichier porte donc ses propres `using`**, y compris pour
`System.IO` ou `System.Collections.Generic`. Constaté deux fois le
17 décembre, sur `DriveInfo` puis sur `List<int>`.

## Utiliser

```
# Voir ce qui serait modifié — n'écrit rien
kurogane apply --theme themes\kurogane-obsidian.json

# Appliquer
kurogane apply --theme themes\kurogane-obsidian.json --commit

# Lister les points de restauration
kurogane list

# Revenir en arrière (simulation, puis réel)
kurogane restore --last
kurogane restore --last --commit

# Forcer le shell à relire les icônes
kurogane refresh-icons            # notification + ie4uinit
kurogane refresh-icons --purge    # purge du cache, redémarre explorer
```

Ouvrir l'explorateur Kurogane :

```
kurogane explorateur
kurogane explorateur C:\Windows\System32 --theme themes\kurogane-obsidian.json
```

Remplacer la barre des tâches et habiller les fenêtres, à chaud :

```
kurogane barre --theme themes\kurogane-obsidian.json
kurogane probe-chrome --theme themes\kurogane-obsidian.json
```

Vérifier que le pack d'icônes et le projet sont d'accord :

```
kurogane probe-pack --theme themes\kurogane-obsidian.json
```

Les sondes de l'explorateur. Elles ne font que lire, et chacune répond à une
question qui s'est réellement posée :

```
kurogane probe-explorateur --espace           # qui déclare un verbe, qui s'énumère
kurogane probe-explorateur --presse-papiers   # quels formats le presse-papiers porte
kurogane probe-explorateur --reseau           # quelle énumération voit un poste du réseau
```

La couche bureau a la sienne, qui relève son propre état à chaque tour de
veille — visible, réduite, masquée par le compositeur, rang dans la pile :

```
kurogane bureau --theme themes\kurogane-obsidian.json --tracer
```

La dernière a servi à trancher un faux bogue : toutes les stratégies
d'énumération voyaient le même poste, et c'est le filtre des éléments cachés
qui vidait le nœud « Réseau ».

Substitution d'icônes dans un binaire du shell — voir *Niveau 3* plus bas :

```
kurogane substituer-mun --theme themes\kurogane-obsidian.json
kurogane substituer-mun --theme themes\kurogane-obsidian.json --commit --autoriser-fichier-systeme
kurogane restaurer-mun --commit
kurogane etat-mun
```

Diagnostics, tous en lecture seule sauf `probe-icons` :

```
kurogane probe-taskbar              # inventaire des réglages de la barre
kurogane probe-taskbar-fenetres     # hiérarchie des fenêtres de la barre
kurogane probe-mun [--binaire <nom>]  # catalogue des icônes d'un binaire
kurogane probe-mun-ecriture         # valide le graveur de ressources sur copie
kurogane probe-icons [--commit]     # écrit une icône témoin dans les cibles candidates
```

Un `.ico` remplacé sans changer de nom ne produit aucune modification de
registre : le registre stocke un chemin, pas un contenu. C'est le rôle de
`refresh-icons --purge`, le cache d'icônes survivant à un redémarrage
d'explorer.

Points de restauration : `%LOCALAPPDATA%\Kurogane\snapshots\`
Journaux : `%LOCALAPPDATA%\Kurogane\logs\`

Les modules de niveau 1 (mode sombre, accent, fond d'écran, icônes du Bureau,
dossiers du profil) n'exigent aucune élévation. Les icônes génériques — dossier,
lecteur, flèche de raccourci — écrivent dans `HKEY_LOCAL_MACHINE` et demandent
une invite administrateur. Sans élévation, l'outil l'annonce avant de poser le
point de restauration et n'écrit rien : la permission est vérifiée clé par clé,
l'élévation ne la garantissant pas.

## Installer et retirer

```
kuroganew.exe installer --theme themes\kurogane-obsidian.json
```

Une fenêtre, quatre cases, et le journal qui défile pendant que ça
travaille. `kurogane.exe` pose les mêmes questions dans le terminal, et
`--tout` les retient sans rien demander. Le moteur est le même : la fenêtre
ne fait que lui passer quatre booléens.

Les pièces proposées : l'apparence du système, les icônes du shell,
l'explorateur par défaut, et le lancement de la barre et du bureau à
l'ouverture de session.

### Pourquoi une installation

Le registre et les `desktop.ini` stockent des chemins **absolus** vers les
icônes. Tant que l'outil tourne depuis son dossier de compilation, c'est ce
dossier qui est inscrit partout, et le déplacer casse tout en silence.

La correction n'a rien demandé de particulier : un thème résout ses chemins
relatifs depuis **son** dossier. Posé dans `%LOCALAPPDATA%\Kurogane\themes\`,
à côté des ressources, il écrit déjà les bons chemins. Il suffisait de cesser
de travailler depuis le dossier de compilation.

`%LOCALAPPDATA%` et non `Program Files` : tout ce que l'outil écrit par
défaut est en HKCU, pour l'utilisateur courant, sans élévation. S'installer à
l'échelle de la machine demanderait des droits que le reste du projet se
refuse.

### Rien ne sort du socle

L'installateur **compose** le thème selon les choix. Les sections étant
nullables, écarter une pièce revient à annuler sa section, et son module se
déclare « non concerné ». Aucun mécanisme parallèle, aucune liste de modules
à tenir en double. La planification et le rappel au système sont partagés
avec `apply` — les dupliquer les aurait fait diverger à la première règle
ajoutée d'un seul côté.

Conséquence : tout ce que l'installation pose est capturé, et se défait.

### Retirer

```
kurogane desinstaller --commit
```

ou le bouton de la fenêtre, qui demande confirmation en deux clics.

L'ordre n'est pas négociable, et c'est tout l'intérêt d'en faire un geste :

1. **Les pièces**, parce que la couche bureau réveille la vue de Windows en
   se fermant, et qu'un exécutable en cours ne s'efface pas.
2. **Les clés**, tant que les points de restauration existent — ils vivent
   dans le dossier qu'on s'apprête à supprimer. Tous les points sont remontés,
   du plus récent au plus ancien : chacun enregistre l'état d'**avant** son
   application, et les prendre dans l'autre sens réécrirait des valeurs
   intermédiaires par-dessus les originales.
3. **Les fichiers**. Les journaux restent : celui de la désinstallation
   s'écrit pendant qu'elle se déroule, et c'est la seule trace qui restera si
   quelque chose a mal tourné.

### Deux choses apprises à l'usage

**`CloseMainWindow` ne ferme pas une fenêtre-outil.** La barre et la couche
bureau portent `WS_EX_TOOLWINDOW` — elles n'ont rien à faire dans le
sélecteur de fenêtres — et .NET ne les reconnaît alors pas comme « fenêtre
principale ». Elles devaient donc toujours être tuées, et aucun de leurs
nettoyages ne s'exécutait : la barre de Windows ne revenait pas, la vue des
icônes restait endormie. On s'adresse maintenant à chaque fenêtre par
`PostMessage(WM_CLOSE)`.

**Une pièce lancée en administrateur reste hors de portée.** Un processus
ordinaire ne peut ni lire son module ni fermer sa fenêtre. Le cas est compté
et nommé plutôt qu'avalé par un `catch` — c'est exactement ce qui faisait
échouer la copie sans qu'on sache pourquoi. La barre et la couche bureau
n'ont aucun besoin de droits administrateur, et plusieurs inconvénients à
les avoir.

Chaque pièce ne tourne qu'en un exemplaire, par un verrou nommé. Trois
occasions de doublon : l'installateur, la clé `Run`, le lancement à la main.

## Le fichier de thème

```json
{
  "name": "Kurogane Obsidian",
  "version": "0.3.1",

  "darkMode":  { "apps": true, "system": true },

  "accent": {
    "color": "#C8102E",
    "titleBars": true,
    "taskbarAndStart": true,
    "transparency": false
  },

  "wallpaper": {
    "path": "../assets/wallpapers/Wallpaper_Kurogane.jpg",
    "style": "fill"
  },

  "taskbar": {
    "alignment": "left",
    "size": "small",
    "search": "icon",
    "combineButtons": "always",
    "secondsInClock": true
  },

  "startMenu": {
    "layout": "morePins",
    "recentFiles": false
  },

  "icons": {
    "directory": "../assets/icons",
    "cePc": "ce-pc.ico",
    "corbeilleVide": "corbeille-vide.ico",
    "corbeillePleine": "corbeille-pleine.ico",
    "dossier": "dossier.ico",
    "lecteur": "lecteur.ico",
    "raccourciFleche": "raccourci-fleche.ico"
  }
}
```

La section `icons` accepte quinze entrées ; l'exemple n'en montre que six.

Trois sections supplémentaires, facultatives, n'interviennent pas dans
`apply` : elles décrivent des effets posés à chaud ou l'apparence de
fenêtres que Kurogane dessine lui-même.

| Section        | Lue par                     | Contenu |
| -------------- | --------------------------- | ------- |
| `barre`        | `barre`                     | nœud, état, suffixe de date et épingles de la barre Kurogane |
| `fenetres`     | `barre`, `probe-chrome`     | `coinsCarres`, `barreTitre`, `texteTitre`, `bordure` |
| `contraste`    | `contraste`                 | la palette du thème de contraste, décrite en rôles |

La section `explorateur` est à cheval sur les deux : la fenêtre y lit son
comportement, et `apply` y lit **`defaut`**.

```json
"explorateur": {
  "defaut": true,
  "ouvertureSimpleClic": false,
  "afficherCaches": true,
  "afficherSysteme": true
}
```

Une dernière section, `demarrage`, n'apparaît dans aucun thème livré :
c'est une décision d'installation et non de thème, et c'est l'installateur
qui la compose quand la case est cochée. Elle pose deux valeurs sous `Run`,
en HKCU, par le socle — donc `restore` les défait.

`defaut` désigne Kurogane comme ouvreur de dossiers et des nœuds de
l'espace de noms. Il relève du socle comme le reste : `apply` le pose,
`restore --last --commit` le retire. Absent ou faux, le double-clic reste à
l'Explorateur de Windows.

```json
"fenetres": {
  "coinsCarres": true,
  "barreTitre": "#120A0C",
  "texteTitre": "#E8DFE1",
  "bordure": "#C8102E"
}
```
Chaque entrée est facultative et une icône absente laisse celle de Windows en
place.

Toute section absente est simplement ignorée : un thème qui ne déclare que
`accent` ne touchera pas au fond d'écran. Les chemins relatifs sont résolus
depuis le dossier du fichier de thème.

Ajustements acceptés pour le fond d'écran : `fill`, `fit`, `stretch`,
`center`, `tile`, `span`.

## Architecture

```
src/Kurogane/
├── Core/
│   ├── ChangeRecord.cs      Trace sérialisable d'une modification, et son inverse
│   ├── RegistryChange.cs    Écriture de registre : capture, contrôle d'accès, inverse
│   ├── FileChange.cs        Écriture de fichier : contenu, attributs, fusion desktop.ini
│   ├── OwnershipChange.cs   Prise de possession d'une clé protégée (voir plus bas)
│   ├── FileOwnership.cs     Prise de possession d'un fichier et de son dossier
│   ├── Privileges.cs        SeTakeOwnership / SeRestore
│   ├── PeResources.cs       Arbre de ressources d'un PE, remplacement sur place
│   ├── MunPatcher.cs        Plan de substitution d'un groupe d'icônes
│   ├── SourceIco.cs         Images d'un .ico à la taille demandée
│   ├── IcoReader.cs         Lecture de .ico, décodage des bitmaps 32 bits
│   ├── Shell.cs             Redémarrage de l'Explorateur
│   ├── PngWriter.cs         Encodeur PNG sans dépendance (ZLibStream)
│   ├── Snapshot.cs          Point de restauration (write-ahead, écriture atomique)
│   ├── Journal.cs           Journal console + fichier
│   ├── IconCache.cs         Rafraîchissement et purge du cache d'icônes
│   ├── IcoWriter.cs         Écriture de .ico multi-résolution, sans dépendance
│   ├── Elevation.cs         Droit d'écriture effectif dans HKLM
│   ├── Unique.cs            Verrou nommé : une pièce, un exemplaire
│   └── ColorUtil.cs         Conversions ABGR / ARGB, nuancier d'accent
├── Modules/
│   ├── IThemeModule.cs      Plan() sans effet de bord, PostApply() notifie
│   ├── DarkModeModule.cs
│   ├── AccentModule.cs
│   ├── WallpaperModule.cs
│   ├── DesktopIconsModule.cs    Icônes du Bureau            (HKCU)
│   ├── SpecialFoldersModule.cs  Dossiers du profil          (desktop.ini)
│   ├── ShellIconsModule.cs      Dossier, lecteur, raccourci (HKLM)
│   ├── TaskbarModule.cs         Barre des tâches, menu Démarrer (HKCU)
│   ├── ExplorateurDefautModule.cs  Ouvreur de dossiers et de nœuds (HKCU)
│   └── DemarrageModule.cs       Barre et bureau à l'ouverture (HKCU)
├── Installation/
│   ├── Installateur.cs      Copie, pièces au choix, pose, retrait
│   ├── FenetreInstallateur  La fenêtre : quatre cases et un journal
│   └── ArretNative.cs       Fermer une fenêtre-outil, que .NET ne voit pas
├── Probe/
│   ├── IconProbe.cs         Diagnostic : quelles cibles répondent
│   ├── OwnershipProbe.cs    Diagnostic : clés protégées
│   ├── TaskbarProbe.cs      Inventaire de la barre des tâches (lecture seule)
│   ├── MunProbe.cs          Catalogue des icônes système (lecture seule)
│   ├── MunWriteProbe.cs     Validation du graveur sur copie, contrôle d'intégrité
│   └── MunSubstitution.cs   Substitution réelle, sauvegarde et garde-fou
├── Native/
│   ├── NativeMethods.cs     SystemParametersInfo, WM_SETTINGCHANGE, SHChangeNotify
│   └── ResourceNative.cs    Lecture des ressources d'un module, en données seules
├── Theme/
│   └── ThemeDefinition.cs   Modèle du fichier JSON
├── Barre/                   La barre des tâches Kurogane
├── Bureau/                  La couche bureau
├── Explorateur/             L'explorateur de fichiers
└── Program.cs               CLI
```

Pour ajouter un module : implémenter `IThemeModule` et l'inscrire dans le
tableau `Modules` de `Program.cs`. Le contrat est strict — `Plan()` ne doit
avoir aucun effet de bord. Tout ce qui écrit passe par les objets `IChange`
retournés, donc par la capture et le point de restauration. Deux natures de
modification cohabitent, registre et fichier, sous le même contrat.

## Portée

Ce que l'outil fait, et ce qu'il ne fera pas :

| | |
|---|---|
| **Niveau 1** — `HKCU`, sans élévation | mode sombre, accent, fond d'écran, icônes du Bureau et des dossiers du profil, barre des tâches, menu Démarrer |
| **Niveau 2** — `HKLM`, administrateur | dossier générique, lecteur, flèche de raccourci |
| **Niveau 3** — commande séparée, double autorisation | substitution d'icônes dans `imageres.dll.mun` |
| **Hors thème** — à chaud, rien d'écrit | restylage de la fenêtre de la barre des tâches |
| **Hors périmètre** | `.msstyles` personnalisé, patch d'`uxtheme.dll`, injection de code dans `explorer.exe` |

Le niveau 3 n'est pas appelé par l'application d'un thème. Il existe parce que
cinq entrées du shell — Documents, Images, Musique, Téléchargements, Vidéos
dans l'Accès rapide — sont hors d'atteinte du registre, quatre voies ayant été
testées et écartées.

Un `.msstyles` personnalisé reste hors périmètre : il demande de contourner la
vérification de signature des thèmes, ce que ce projet ne fera pas.

### Une impasse conservée comme outil de diagnostic

`OwnershipChange` et `Privileges` savent prendre possession d'une clé de
registre protégée et restituer son descripteur de sécurité. **Aucun module de
thème ne les appelle** : ils ne servent que la commande `probe-ownership`, qui
exige deux autorisations explicites.

Ce code existe parce qu'on a d'abord cru que les icônes de l'Accès rapide
venaient de clés protégées. Prendre possession de ces clés et y écrire une
icône témoin n'a produit **aucun effet** — elles viennent d'ailleurs, d'où la
voie du `.mun` décrite à la section suivante.

Une précision qui revient souvent : ces clés appartiennent à
`NT AUTHORITY\SYSTEM`, pas à TrustedInstaller. C'est la liste d'accès qui
bloque l'écriture. Parler de « clés TrustedInstaller » confond propriété et
droit d'écriture.

## Niveau 3 — substitution dans un binaire du shell

Cinq entrées de l'Accès rapide — Documents, Images, Musique, Téléchargements,
Vidéos — gardent leurs icônes Windows quoi qu'on écrive dans le registre. Elles
tirent leur image d'une ressource de `C:\Windows\SystemResources\imageres.dll.mun`.

```
kurogane probe-mun                 catalogue des icônes système (lecture seule)
kurogane probe-mun-ecriture        valide le graveur sur une copie
kurogane substituer-mun --theme themes\kurogane-obsidian.json
kurogane substituer-mun --theme themes\kurogane-obsidian.json --commit --autoriser-fichier-systeme
kurogane restaurer-mun --commit
kurogane etat-mun
```

Ce que fait cette commande, et dans cet ordre :

1. le fichier patché est construit **en mémoire**, puis écrit dans un fichier
   d'essai local ;
2. ce candidat subit un contrôle d'intégrité complet : relecture par
   `LoadLibraryEx`, inventaire des ressources, et comparaison **octet pour
   octet** des quelque 3100 ressources qui ne devaient pas changer ;
3. le système n'est touché qu'ensuite.

Le patch est **sur place** : aucun octet n'est déplacé, aucune section
reconstruite. Une image de remplacement doit tenir dans la place de celle
qu'elle remplace — ce qui est toujours le cas, Windows stockant ces tailles
dans le même format que nous.

Le fichier étant mappé par le shell, l'original est renommé sur place et le
nouveau déposé à côté. **Un redémarrage est nécessaire.** L'original renommé
reste dans `SystemResources` ; une copie part aussi dans `%LOCALAPPDATA%`.

### Garde-fou de restauration

La version du fichier d'origine et son empreinte SHA-256 sont enregistrées.
Si, au moment de restaurer, le fichier en place n'est plus celui que Kurogane
a déposé, la restauration est **refusée** : réinstaller un binaire périmé
par-dessus un fichier mis à jour annulerait un correctif de sécurité.

### Ce que cette voie coûte

- La signature de catalogue du fichier ne correspond plus : `sfc /scannow`
  peut vouloir restaurer l'original.
- Une mise à jour cumulative remplacera le fichier et fera disparaître la
  personnalisation.

Ces deux conséquences sont inhérentes à la méthode. Elles ne sont pas
corrigeables, seulement annoncées.

## La barre Kurogane

Le restylage ci-dessus ne change que l'enveloppe : marges, coins, teinte. La
barre reste celle de Windows, dessinée en XAML, hors d'atteinte. Pour aller
plus loin, Kurogane la **remplace**.

```
kurogane barre --theme themes\kurogane-obsidian.json
```

La barre de Windows est masquée, pas désinstallée. La bande d'écran qu'elle
réserve reste réservée — cette réservation ne dépend pas de la visibilité de
la fenêtre — et la nôtre vient s'y loger exactement : aucune négociation de
zone de travail, aucune fenêtre de l'utilisateur déplacée.

Elle porte un module système, une console de lancement, les épinglés du
thème, la liste des fenêtres ouvertes avec aperçu DWM au survol, des jauges
processeur et mémoire, et l'horloge. La mise en page se redimensionne seule :
les onglets de fenêtres se rétrécissent jusqu'à l'icône seule plutôt que de
déborder, pour tenir sur n'importe quelle résolution.

**Rien n'est écrit sur le disque.** La restitution est posée sur `ProcessExit`
autant que dans le `finally` : une exception, un Ctrl+C ou un arrêt brutal
rendent la barre de Windows. Laisser un utilisateur sans barre des tâches
serait la pire sortie possible pour un projet qui promet la réversibilité.

### La voie essayée avant

Avant le remplacement, Kurogane restylait la **fenêtre vivante** de la barre
de Windows — découpage par `SetWindowRgn`, teinte par
`SetWindowCompositionAttribute`. Cette voie ne menait pas au thème visé : la
barre de Windows 11 est dessinée en XAML, et le restylage n'en touche que
l'enveloppe. Le code a été retiré.

Deux constats en sont restés, valables pour toute manipulation de fenêtre
système :

- **Le processus doit être sensible au DPI.** Sans ça, Windows virtualise
  les coordonnées : sur un écran à 125 %, une région est posée de travers.
- **Une teinte posée sur une fenêtre XAML ne tient pas.** Le pont la repeint.
  `SetWindowCompositionAttribute` n'est d'ailleurs pas documenté par
  Microsoft : un échec y est une réponse possible, pas une anomalie.

## Habillage des fenêtres

Si le thème déclare une section `fenetres`, la commande `barre` habille aussi
les barres de titre de toutes les applications : angles vifs, couleur de
caption, de titre et de liseré.

Le mécanisme est celui des attributs DWM documentés par Microsoft depuis
Windows 11 — `DWMWA_WINDOW_CORNER_PREFERENCE`, `DWMWA_CAPTION_COLOR`,
`DWMWA_TEXT_COLOR`, `DWMWA_BORDER_COLOR`. Par fenêtre, depuis l'extérieur,
sans toucher au code des applications et sans rien écrire.

```
kurogane probe-chrome --theme themes\kurogane-obsidian.json
```

La sonde pose les attributs, rapporte ce que DWM répond pour chacun, **mesure
au pixel la couleur réellement affichée avant et après**, puis rend tout.
Cette mesure existe parce qu'un `ok` ne prouve rien : une couleur sombre posée
sur le gris sombre de Windows est invisible à l'œil, et une application qui
peint son propre caption recouvre la valeur sans que rien ne le signale. La
question « accepté ou visible ? » ne se tranche qu'en lisant l'écran.

### Deux limites

**Les applications qui dessinent leur propre barre de titre** n'ont pas de
caption système à colorer : l'Explorateur de Windows 11, les Paramètres, le
Gestionnaire de tâches, le Bloc-notes, VS Code, les navigateurs. Elles
reçoivent les angles vifs et le liseré, rien de plus. Seules les fenêtres à
caption système — PowerShell, `regedit`, les boîtes de dialogue classiques —
changent aussi de couleur de barre de titre.

**DWM n'offre aucun moyen de relire** l'habillage courant d'une fenêtre : il
existe un *setter*, pas de *getter*. « Restaurer » signifie donc rendre le
choix à Windows (`DWMWA_COLOR_DEFAULT`), pas rejouer une valeur capturée comme
le fait le socle de registre. C'est une limite de l'API, sans conséquence ici
puisque rien n'est écrit et qu'une fenêtre fermée emporte son habillage.

## L'intérieur de l'Explorateur — thème de contraste

Les attributs DWM ci-dessus s'arrêtent à l'enveloppe des fenêtres. L'intérieur
de l'Explorateur de Windows 11 est dessiné par WinUI, qui lit ses couleurs
dans ses propres ressources. Un seul mécanisme documenté l'atteint : le
**thème de contraste**, dont les trente-et-une couleurs système sont lues par
le shell, par les contrôles Win32 **et** par WinUI.

```
kurogane contraste --theme themes\kurogane-obsidian.json
kurogane contraste --theme themes\kurogane-obsidian.json --commit
kurogane apply --theme themes\kurogane-obsidian.json --commit
```

Le fichier `.theme` est produit à partir de la section `contraste` du thème,
décrite en **rôles** — `listes`, `surface`, `selection`, `survol`, `cadre` —
et traduite vers les noms hérités de Windows au moment de l'écriture. Dix
valeurs lisibles plutôt que trente-et-une obscures.

Il pointe sur `AeroLite.msstyles`, livré par Windows : on s'y raccroche, on ne
le remplace pas. Aucune signature contournée, aucun fichier système modifié.

### Pourquoi hors du socle

C'est la seule fonction du projet qui n'écrit pas par le socle de registre, et
c'est assumé. Le socle existe parce qu'une écriture de registre n'a pas
d'annulation native. **Un thème en a une** : Paramètres, Accessibilité, Thèmes
contrastés, Aucun — documentée, supportée, accessible à l'utilisateur. Le
principe du projet est « rien d'irréversible », pas « tout passe par le
socle ». Les `.theme` livrés par Windows ne sont pas touchés ; le nôtre est
écrit dans `%LOCALAPPDATA%\Microsoft\Windows\Themes`, et Windows garde
lui-même la trace du thème précédent.

La simulation reste le défaut : sans `--commit`, le fichier est affiché, pas
écrit.

### Trois choses mesurées, pas supposées

**La section `[Control Panel\Cursors]` est obligatoire.** Son absence ne
laisse pas les curseurs en place : Windows efface les dix-sept entrées
existantes. Les thèmes livrés par Microsoft portent cette section pour cette
raison.

**Le fond d'écran doit être redéclaré.** Un thème de contraste vide
`Control Panel\Desktop\WallPaper` s'il ne le mentionne pas — c'est ce que
font les thèmes d'accessibilité livrés.

**Les icônes de bureau sont portées par le `.theme`.** Sans ses sections
`CLSID\{...}\DefaultIcon`, l'application du thème les ferait retomber sur
`imageres.dll`.

### Ce qu'il faut reposer après

Le moteur de thèmes écrase `AppsUseLightTheme` et la colorisation DWM.
`kurogane apply --commit` les repose, et la commande le rappelle en partant.
Trois valeurs de colorisation — `ColorizationBlurBalance`,
`ColorizationColorBalance`, `ColorizationGlassAttribute` — ne sont pas encore
couvertes par le module d'accent : elles restent à la valeur posée par le
thème.

## L'explorateur Kurogane

```
kurogane explorateur [<dossier>] [--theme <fichier.json>]
```

Le thème de contraste atteint l'intérieur de l'Explorateur de Windows, mais
s'arrête aux couleurs. La disposition, le contenu et les éléments d'une
fenêtre appartiennent à l'application qui la dessine. Kurogane écrit donc la
sienne.

**Lecture seule à ce stade** : on liste, on navigue, on ouvre avec
l'application système. Rien n'est créé, renommé ni supprimé.

Navigation au clavier et à la souris, sélection simple et multiple,
arborescence dépliable à chargement différé, filtre instantané sur le nom ou
l'extension, tri par nom, taille, date ou type, volets redimensionnables, et
les icônes du pack Kurogane par extension.

### Mesurer avant d'optimiser

La barre d'état affiche les temps de lecture et de rendu. Ce n'est pas un
ornement : c'est ce qui a décidé de la virtualisation. Sur
`C:\Windows\System32` et ses 4686 entrées, le rendu coûtait 671 ms contre
65 ms de lecture — le problème n'était pas le disque mais l'instanciation de
4686 contrôles. Après virtualisation, 47 ms.

Le chargement progressif, prévu comme chantier suivant, a été abandonné pour
la même raison : une fois le rendu dégonflé, l'attente n'était plus
perceptible.

### La règle du gabarit

**Tout contrôle standard ajouté à l'interface doit porter son propre
`ControlTemplate`.**

Sous un thème de contraste, WPF bascule sur ses gabarits d'accessibilité,
qui redessinent bordures et fonds depuis les couleurs système — `WindowText`
vaut presque blanc dans le thème Kurogane. `BorderThickness="0"` n'y change
rien : c'est tout le gabarit qui est remplacé.

Découvert sur un cadre blanc autour du champ de filtre. Six contrôles ont dû
être regabarités depuis : `TextBox`, `TreeViewItem`, `ToggleButton`,
`ScrollBar`, `RadioButton`, `GridSplitter`.

### Nommer, renommer

Créer un dossier ouvre directement la saisie de son nom, et `F2` la rouvre
sur n'importe quelle entrée : un dossier appelé « Nouveau dossier » n'est
utile à personne. Le nom est sélectionné sans son extension, comme le fait
l'Explorateur — renommer `rapport.pdf` porte presque toujours sur
`rapport`.

Un défaut repéré à la relecture, pas à l'exécution : le gestionnaire de
clavier est branché sur `PreviewKeyDown` de la liste, et cet événement
descend du parent vers l'enfant. Pendant une saisie, il voyait donc les
touches avant le champ : `Suppr` aurait supprimé le fichier qu'on était en
train de renommer, et `Entrée` l'aurait ouvert. Le champ est désormais seul
maître des touches tant qu'une édition est ouverte. La surveillance du
dossier se tait pour la même raison : relire aurait reconstruit les cartes
et effacé la frappe en cours.

### Ne rien perdre du menu de Windows

Notre menu couvre les actions courantes. Il ne peut pas couvrir toutes
celles de Windows, et c'est structurel : « Envoyer vers », « Compresser »,
« Ouvrir dans le Terminal », et surtout tout ce que les logiciels installés
ajoutent — 7-Zip, Git, un antivirus. Aucun inventaire écrit à l'avance ne
connaîtra ce qui n'est pas encore installé sur la machine.

La seule façon de ne rien perdre est de demander au shell le menu qu'il
aurait construit lui-même. L'entrée « AFFICHER PLUS D'OPTIONS » est en bas
du menu, aussi accessible par `Maj+F10`.

**Demander le menu ne veut pas dire le laisser dessiner.** La première
version laissait Windows afficher le sien : toutes les entrées y étaient,
mais le menu tranchait au milieu d'une fenêtre qui porte le thème. On lit
maintenant sa structure — libellés, raccourcis, séparateurs, états,
sous-menus — et l'explorateur la redessine avec ses propres gabarits. Seule
l'exécution retourne au shell, qui seul sait ce que fait chaque verbe.

La mise en œuvre passe par `IShellItemArray.BindToHandler` puis
`IContextMenu`, et la lecture par `GetMenuItemInfo` / `GetMenuString` —
sans paquet NuGet, comme le reste. Un détail décide du résultat : un
sous-menu est vide tant que le shell n'a pas reçu `WM_INITMENUPOPUP`, car
il ne le garnit qu'au moment où il croit que Windows va le déplier. On le
lui envoie nous-mêmes, par `IContextMenu3`, à l'ouverture du sous-menu.

L'objet COM et le menu natif restent en vie tant que le menu est
affiché : l'identifiant d'une commande n'a de sens que pour l'instance qui
l'a produit.

### L'accès rapide, celui de Windows

Le volet affiche les dossiers épinglés, dans leur propre section au-dessus
des nœuds système — une liste que l'utilisateur tient lui-même ne se
présente pas au même plan que ce que la machine impose.

C'est l'accès rapide de Windows qui est lu, pas une liste à nous. La raison
est pratique : « Épingler à l'accès rapide », que le menu contextuel expose
désormais, écrit dans cette liste-là. Épingler depuis Kurogane fonctionne
donc sans une ligne de plus, et les épingles existantes sont déjà là.

L'accès rapide n'étant pas un dossier du disque mais un nœud de l'espace de
noms, il passe par le shell : `SHCreateItemFromParsingName` puis
`IEnumShellItems`. C'est le premier morceau de la bascule que
`ISourceNoeuds` prévoyait pour « Ce PC » et « Réseau ».

**Un filtre nécessaire** : ce nœud mêle les épingles de l'utilisateur aux
dossiers que Windows a jugés fréquents et ajoutés de lui-même — un
« Nouveau dossier » créé la veille s'y invite. Seule la propriété
`System.IsPinnedToNameSpaceTree` les distingue, lue par `IShellItem2`. Si
elle ne répond pas, tout est montré : afficher un dossier de trop vaut
mieux que perdre une épingle.

### Chercher

Le champ filtre la liste déjà chargée à chaque frappe. **Entrée** reprend le
même motif et part chercher récursivement depuis le dossier affiché ;
**Échap** revient au dossier, en gardant le motif.

Les résultats s'affichent au fil du parcours. Chercher dans `C:\Windows`
prend des dizaines de secondes : attendre la fin reviendrait à ne rien
afficher. Le découpage se fait au temps — 120 ms — et non au nombre de
dossiers, parce qu'un dossier de quatre entrées et un de quatre mille ne
coûtent pas la même chose. Arrêt à 5000 résultats, signalé dans la barre
d'état.

Les règles du motif vivent dans un seul fichier, `Filtrage.cs` : pendant une
recherche, continuer à taper restreint ce qui remonte, et deux
implémentations qui divergeraient feraient disparaître des résultats sans
rien dire.

**Deux corrections venues de l'usage.** L'extension se compare par début et
non en entier : on tape caractère par caractère, et exiger l'extension
complète affichait zéro résultat sur `*.d` et `*.dl` avant de tout faire
apparaître sur `*.dll`. Un filtre muet tant qu'il n'est pas fini n'aide pas
à chercher.

Et la correspondance est **soulignée dans le nom**. Un filtre sur `me` qui
retient `aadWamExtension.dll` a raison — `aadWa`**`mE`**`xtension` — mais le
nom est tronqué sur la carte et le résultat a l'air arbitraire. Quand la
correspondance tombe trop loin, le début du nom est sacrifié pour la ramener
dans le cadre : c'est la fin que WPF tronque.

### Cachés et système

Deux bascules dans la barre de tri, **indépendantes** : `CACHÉS` retranche
les entrées portant l'attribut Caché, `SYSTÈME` celles portant l'attribut
Système. Une entrée qui porte les deux demande les deux. `Ctrl+H` bascule
la première.

Les deux sont actives par défaut : les bascules retranchent, elles
n'ajoutent pas. Partir de la vue complète évite qu'un dossier paraisse vide
sans qu'on sache pourquoi. Le thème donne le point de départ
(`afficherCaches`, `afficherSysteme`) ; la bascule n'y réécrit rien.

**Une première version avait un trou**, et c'est l'usage qui l'a montré :
elle copiait Windows — « cachées » d'un côté, « cachées ET système » de
l'autre. Un dossier marqué Système sans être Caché, ce qu'est à peu près
tout `System32`, n'était alors filtré par aucune des deux. Les boutons ne
changeaient rien de visible, ce qui est pire qu'une absence de réglage.

La règle actuelle s'écarte donc de l'Explorateur, qui montre toujours les
fichiers système non cachés. Elle a pour elle de faire exactement ce que
ses étiquettes annoncent.

Une entrée retranchable s'affiche **en retrait** quand elle est montrée.
La montrer sans la distinguer la ferait passer pour un fichier ordinaire,
ce qui est pire que de la masquer.

Le filtre de la recherche récursive applique la même règle, à la main et
non par `AttributesToSkip` : cette option écarte dès qu'*un* attribut
correspond, et les deux chemins divergeraient.

### L'espace de noms du shell

« Ce PC », « Réseau », la corbeille, les bibliothèques, le panneau de
configuration. Ce ne sont pas des dossiers du disque, et la sonde l'a
établi avant qu'une ligne soit écrite : l'énumération COM les atteint tous,
mais **une partie de leur contenu n'a aucun chemin de fichier**.
`SourceFichiers`, qui ne sait raisonner qu'en chemins, ne pouvait pas
suffire.

`SourceHybride` compose plutôt qu'elle ne remplace. Une seule question
décide de la source — `Directory.Exists` — et le listage du disque, éprouvé
et mesuré, garde tout ce qui le concerne, virtualisation comprise. Un
dossier réel atteint depuis « Ce PC » retombe donc naturellement sur le code
habituel, parce que le shell rend un vrai chemin pour un vrai dossier.

Les nœuds sont résolus par leur **CLSID canonique** (`::{20D04FE0-…}`), pas
par la forme `shell:MyComputerFolder`. Cette dernière est une commodité
comprise par la boîte « Exécuter » ; `SHCreateItemFromParsingName` l'a
refusée, et les cinq nœuds disparaissaient du volet sans un mot.

`Entree.Virtuel` marque un élément sans fichier derrière lui. Copier,
renommer, supprimer, déposer y sont refusés **avant le clic** plutôt
qu'échouer dans `SHFileOperation` avec un nom d'analyse. Un nœud qui
n'énumère rien le dit en barre d'état : une grille vide ne distingue pas un
dossier vide d'une lecture ratée, et « Réseau » sans découverte réseau est
légitimement vide.

Un applet du panneau de configuration se déclare dossier mais son contenu
est une page dessinée par la vue du shell, pas une liste. Y naviguer ne
montrera jamais rien, quelle que soit l'énumération : il est rendu à
Windows, qui sait l'afficher.

### Coller ce qui n'a pas de chemin

Un copier venu d'une machine hôte, d'une archive ouverte ou d'une pièce
jointe ne pose pas de `CF_HDROP` — il n'y a pas de chemin à annoncer, le
fichier n'existe sur aucun disque. Le presse-papiers porte alors
`FileGroupDescriptorW` et `FileContents` : un descripteur, puis un flux.

Décoder ces formats à la main serait sans fin. Or **coller, pour le shell,
est un dépôt** : on lui demande la cible de dépôt du dossier et on lui passe
l'objet du presse-papiers tel quel. Il gère tous les formats, sa
progression et ses questions de remplacement.

Le chemin `CF_HDROP` est inchangé — éprouvé, mesuré, il garde ce qui le
concerne. Le repli n'est emprunté que là où il n'a rien à dire.

### Mosaïque et liste

`Ctrl+L`, ou la bascule à droite de la barre de tri. En liste, une colonne
occupant toute la largeur, lignes de 28 px.

La géométrie reste au panneau et ne passe pas à l'élément : la
virtualisation suppose des cellules de taille connue d'avance, sans quoi il
faudrait mesurer les mille entrées d'un dossier pour savoir où commence la
millième.

Deux gabarits plutôt qu'un seul paramétré. Une carte et une ligne ne
diffèrent pas par une marge : elles ne placent pas les mêmes choses aux
mêmes endroits, et un gabarit unique truffé de déclencheurs serait plus
fragile que deux gabarits courts.

Les largeurs de colonnes vivent sur la fenêtre. L'en-tête, où la poignée est
tirée, et les lignes, qui ne peuvent pas le voir depuis leur gabarit, n'ont
que ce point commun pour s'accorder.

**Les poignées sont des `Thumb`, pas des `GridSplitter`.** Le splitter
applique sa propre règle — il prend la largeur au voisin immédiat — et tirer
le bord de DATE rétrécissait TYPE. Ce n'est pas ce qu'on attend d'un bord de
colonne. Le Thumb ne fait que rapporter le geste ; la fenêtre décide, et le
nom, resté élastique, absorbe.

Les en-têtes font deux gestes que sépare la distance parcourue, comme le
lasso : un clic trie et inverse, un glissement échange TYPE et DATE. Les
largeurs suivent la colonne déplacée, sinon l'échange ressemblerait à un
redimensionnement ; les poignées restent à l'emplacement, puisque c'est un
bord qu'on tire et non une donnée.

![L'explorateur en mode liste](docs/apercu-explorateur-liste.png)

Le grossissement va de 80 à 200 %, par le curseur de la barre d'état ou
`Ctrl+molette`. Il porte sur l'en-tête **et** sur la liste, sinon les
colonnes cesseraient de tomber en face. Transformation de mise en page et
non de rendu : le texte est redessiné à sa taille réelle, net, au lieu
d'être une image agrandie.

### Ce qui manque

Ouverture dans un nouvel onglet, et le tri qui ne calcule pas le poids des
dossiers. Les colonnes s'échangent mais ne se réordonnent pas librement —
avec deux colonnes mobiles, la distinction n'a pas encore de conséquence.

Une nuance à poser avant d'y toucher, parce qu'elle décide du comportement :
**« rien d'irréversible » encadre ce que Kurogane décide, pas ce que
l'utilisateur demande.**

Supprimer un fichier est une décision de l'utilisateur. Kurogane l'exécute
comme le ferait l'Explorateur — corbeille par défaut, suppression définitive
sur Maj+Suppr — parce que c'est la convention du système et ce qu'on attend
d'un gestionnaire de fichiers. Se montrer plus prudent que l'Explorateur sur
un geste explicite serait un défaut, pas une vertu : l'outil se méfierait de
son utilisateur.

La règle vaut pour ce que Kurogane entreprend de lui-même. Les modifications
du système par `apply` en relèvent, et c'est pour elles que le socle existe.
Le **mode de rangement automatique** du cahier des charges en relèvera plus
encore : là, Kurogane décidera fichier par fichier sans validation
individuelle, et chaque déplacement devra être journalisé et défaisable.

## Kurogane comme ouvreur de dossiers

Le thème le porte, par `explorateur.defaut` : `apply` pose la désignation,
`restore --last --commit` la retire, comme pour tout le reste.

```
kurogane apply --theme themes\kurogane-obsidian.json --commit
```

Une commande séparée fait la même chose sans toucher au thème, pour
l'essayer ou pour un thème qui ne la demande pas :

```
kurogane explorateur --defaut --theme themes\kurogane-obsidian.json --commit
```

Un double-clic sur un dossier ouvre alors l'explorateur Kurogane. Des clés
en HKCU, sans élévation, par le socle — donc tout se défait.

**Ce qui compte est la désignation du verbe, pas son nom.**
`HKLM\Software\Classes\Directory\shell` vaut `none` : Windows déclare
qu'un dossier n'a pas de verbe par défaut, et définir un verbe « open » sans
le désigner ne déclenche rien. La sonde avait d'abord conclu à tort que les
associations ne gouvernaient pas l'ouverture d'un dossier, faute d'avoir
visé cette valeur.

UCPD — le pilote qui protège les associations de Microsoft — n'intercepte
aucune de ces écritures, mesuré avant toute conclusion.

Un filet accompagne le remplacement : si la fenêtre Kurogane ne démarre pas,
le dossier est rouvert avec l'Explorateur. Sans lui, une version cassée
priverait l'utilisateur de tout moyen d'ouvrir un dossier — y compris pour
aller réparer.

### Les nœuds de l'espace de noms aussi

« Ce PC », la corbeille, le réseau et les bibliothèques sont désignés de la
même façon, sur le `shell` de leur CLSID. La sonde avait relevé que « Ce PC »
y déclare déjà `none`, exactement comme un dossier, et que les autres n'ont
aucune clé : HKCU prime, donc une désignation y suffit sans élévation. Le
double-clic depuis le bureau de Windows ouvre Kurogane, et le verbe apparaît
au menu contextuel.

La commande porte le nom d'analyse **en dur** plutôt que `%1` : ces nœuds
n'ont pas de chemin de fichier, et ce que le shell substituerait n'est pas
garanti. Chaque clé ne vaut que pour son nœud, donc rien n'est perdu à
l'écrire.

### Ce que ça ne couvre pas

**Win+E** reste à l'Explorateur : il passe par une autre clé, et la
stratégie qui la visait n'a rien donné.

Ce réglage ne vit pas encore dans le thème : il s'applique par une commande
à part, donc `apply` ne le pose ni ne le retire. Il devrait rejoindre le
thème comme tout le reste.

## La couche bureau

Le menu contextuel du bureau appartient à une `SysListView32` logée dans un
`SHELLDLL_DefView`, enfant d'une fenêtre d'`explorer.exe`. Le thématiser
demanderait de se greffer dans ce processus — exclu. La seule voie
compatible est d'occuper le bureau.

`probe-bureau --essai` l'a établi avant qu'une ligne soit écrite, sur
Windows 11 22621 : la vue vit sous `Progman` parmi 18 racines dont 17
`WorkerW`, le masquage prend, il tient au-delà de trois secondes, et la vue
revient intacte. `ShowWindow` n'écrit rien — il n'y a donc aucun état à
restaurer, seulement une fenêtre à réafficher.

```
kurogane bureau --theme themes\kurogane-obsidian.json
kurogane bureau --reveiller
```

La couche occupe le terminal jusqu'à `Ctrl+C`. Trois filets la rendent :
`Ctrl+C`, un gestionnaire `ProcessExit`, et `--reveiller` pour le cas où le
processus serait tué sans pouvoir se défendre. La vue est **cherchée au
moment de rendre**, jamais retenue au moment d'endormir : si l'Explorateur a
redémarré entre-temps, l'ancienne poignée ne désigne plus rien.

### Une fenêtre indépendante, pas une fille de Progman

La technique des moteurs de fonds d'écran animés consiste à devenir fille de
`Progman`. Elle lie la couche au sort du shell : `explorer.exe` redémarre,
`Progman` disparaît, et ses filles avec lui. La couche est donc une fenêtre
indépendante, maintenue juste au-dessus de `Progman` par un filtre sur
`WM_WINDOWPOSCHANGING` — pas `HWND_BOTTOM`, qui la ferait passer *sous* le
peintre du fond d'écran.

Elle couvre tout l'écran virtuel pour que le fond d'écran ne s'arrête pas
net, mais son **contenu** se replie dans la zone de travail : une icône sous
la barre des tâches serait invisible.

### Deux menus d'origines différentes

Le clic droit du bureau mêle deux sources, et les confondre a coûté deux
corrections.

Les entrées du **shell** — « Nouveau », « Paramètres d'affichage »,
« Personnaliser », et ce que les tiers déclarent — viennent du bureau comme
nœud de l'espace de noms, par `SHGetDesktopFolder` puis `CreateViewObject`.
Le dossier `Desktop` du disque, lui, ne donne que « Nouveau », « Coller »,
« Propriétés » : c'est ce qui avait produit un menu réduit au minimum.

Les entrées de la **vue** — « Affichage », « Trier par », « Actualiser »,
« Coller » — ne viennent d'aucune source du shell. `probe-bureau --menu` l'a
montré en relevant les trois points d'extension possibles. Elles sont
fournies par `CDefView`, c'est-à-dire par la vue que nous venons d'endormir,
et elles agiraient sur une liste invisible. **Elles nous appartiennent.**

Même leçon pour les raccourcis : un menu contextuel affiche un raccourci,
il ne l'installe pas. `Ctrl+C` et `Ctrl+X` ont dû être écrits alors que
« Copier » et « Couper » figuraient déjà au menu.

### Ce que la couche sait faire

Les icônes viennent du dossier Bureau de l'utilisateur **et** de celui de
tous les utilisateurs, que Windows fusionne — n'en lire qu'un ferait
disparaître les raccourcis installés pour la machine. Entrées cachées et
système écartées, comme le bureau de Windows.

Sélection simple, multiple et au cadre ; `Ctrl+A` ; double-clic pour ouvrir ;
`Suppr` et `Maj+Suppr` ; copier, couper, coller ; tri par nom, taille, type
ou date ; trois tailles d'icônes ; `F5`.

`Ctrl+Z` défait ce que **Kurogane** a fait, pas ce que Windows a fait : le
shell tient sa propre pile d'annulation, à laquelle aucune API publique ne
donne accès. Les fichiers à défaire sont relevés en comparant le dossier
avant et après, et non déduits des sources — le shell renomme en cas de
collision.

### Les positions, en cellules et non en pixels

Windows garde les siennes dans un format interne qu'on ne lira pas. Les
nôtres vivent dans `%LOCALAPPDATA%\Kurogane\bureau.json` — un état
d'utilisateur, pas une donnée du projet, qui doit survivre au déplacement
de l'exécutable.

**Ce sont des cellules de grille, pas des pixels.** Windows aligne de toute
façon sur une grille, et une cellule survit à un changement de taille
d'icônes ou de résolution. Une seule fonction connaît les pixels ; tout le
reste raisonne en cellules.

Trois conflits sont tranchés explicitement plutôt que laissés au hasard :
deux chemins qui revendiquent la même place — le premier arrivé la garde ;
une icône déposée sur une case occupée — les deux échangent, parce que
l'utilisateur a désigné une place ; un fichier renommé — il perd la sienne
et reprend la première libre, comme sous Windows.

Un dépôt **sur un dossier** n'est plus un geste de mise en page mais une
opération sur fichiers : le dossier accueille.

### Le glissement, interne puis système

Tant que le curseur reste sur le bureau, le déplacement est interne et les
icônes suivent le curseur. Dès qu'une autre fenêtre passe dessous, elles
reprennent leur place et la main passe à `DoDragDrop`.

La bascule était nécessaire : un déplacement interne capture la souris, et
une fenêtre qui capture ne peut rien laisser sortir. Le critère « le
curseur a quitté la fenêtre » n'aurait rien donné — la couche couvre tout
l'écran — il faut demander à Win32 quelle fenêtre est au-dessus de nous à
cet endroit.

L'explorateur Kurogane publie et reçoit le même `CF_HDROP`, et la règle du
dépôt vit dans `Explorateur/Depot.cs`, partagée par les deux.

### Ne pas lancer en administrateur

Windows isole les privilèges d'interface : un processus en intégrité
moyenne — l'Explorateur, par exemple — **ne peut pas déposer sur la fenêtre
d'un processus élevé**. Les messages sont filtrés avant d'arriver : pas
d'erreur, pas de refus visible, juste un dépôt qui n'arrive jamais.

Aucun des modules de bureau ou d'explorateur n'a besoin de droits
d'administrateur. Un terminal élevé par habitude casse silencieusement tout
dépôt venu du reste du système. Par filet, les messages `WM_DROPFILES`,
`WM_COPYDATA` et `WM_COPYGLOBALDATA` sont explicitement autorisés sur nos
fenêtres — mais la vraie réponse est de ne pas élever.

### « Afficher le bureau » traverse la couche

Win+D, ou le coin de la barre des tâches, fait disparaître les icônes
Kurogane. Quatre correctifs ont été posés puis retirés avant de mesurer
pour de bon : gardes sur `WM_SYSCOMMAND`, `WM_SHOWWINDOW` et `WM_SIZE`,
retournement du masquage dans le filtre de position, correction d'ordre
d'empilement, puis règle de rang. Aucun n'a rien changé.

La sonde `bureau --tracer` a tranché. Pendant le repli, la couche est
`visible=True`, `reduite=False`, `masqueeDWM=0`, `rect=0,0,2560x1440`,
**rang 92 sur 143 avec Progman au 95** — donc au-dessus de lui. Rien ne
bouge au moment où elle cesse d'être visible.

Le masquage est donc l'œuvre du **compositeur** : Windows 11 ne réordonne
pas les fenêtres pour « Afficher le bureau », il demande à DWM de composer
le bureau par-dessus. Aucune API de fenêtre n'y donne prise.

Le seul levier restant serait de faire de la couche une fille du peintre
du bureau — ce que l'architecture a refusé dès le départ, et pour une
raison qui tient toujours : c'est le chemin qui mène à l'injection de code
dans le shell.

### Ce qui manque

Le multi-écran pour le placement automatique : `Retraits()` ne lit qu'une
zone de travail, celle de l'écran principal, donc la barre des tâches des
autres moniteurs est ignorée. Non corrigé faute de pouvoir le vérifier —
la machine d'essai n'a qu'un écran.

## État

v1.0.0 — mode sombre, accent, fond d'écran, 15 icônes réparties sur trois
mécanismes (registre utilisateur, registre machine, `desktop.ini`), barre des
tâches et menu Démarrer.

**Kurogane s'installe et se retire en un bouton.** L'installation copie dans
`%LOCALAPPDATA%\Kurogane`, pose les pièces choisies et les lance ; la
désinstallation les arrête, défait toutes les clés posées depuis le premier
jour, et supprime les fichiers. Les deux passent par le socle, donc rien
n'échappe à la capture.

En commandes séparées : la substitution de ressources dans
`imageres.dll.mun` pour les cinq entrées de l'Accès rapide, la barre des
tâches de remplacement, l'habillage des fenêtres par attributs DWM, le thème
de contraste qui atteint l'intérieur de l'Explorateur, et l'explorateur
Kurogane — navigation, arborescence, filtrage, copier-couper-coller,
corbeille et suppression définitive, création et renommage en place, le
menu complet du shell redessiné au thème, et la couche bureau qui endort la
vue de Windows pour afficher la sienne.

L'explorateur affiche aussi l'espace de noms du shell — « Ce PC », réseau,
corbeille, bibliothèques, panneau de configuration — et Kurogane s'y est
désigné comme ouvreur, au même titre que pour les dossiers. Deux
affichages, mosaïque et liste, celle-ci avec des colonnes dimensionnables
et échangeables et un grossissement de 80 à 200 %. Le collage accepte les
fichiers sans chemin, ce qui couvre du même coup les archives ouvertes, les
pièces jointes et les transferts depuis une machine hôte.

Le pack compte 71 icônes, en noms français, vérifiables par `probe-pack` :
elle confronte le dossier à ce que le thème, la barre et la table des types
de fichiers référencent, et signale aussi bien les noms demandés sans
fichier que les fichiers que rien ne lit.

### Trois limites constatées, non contournables

**Les widgets de la barre des tâches.** `TaskbarDa` est intercepté au niveau
du noyau par le *User Choice Protection Driver* (`ucpd.sys`), introduit par
Microsoft en 2024. Aucune élévation ne passe outre, et la stratégie de
remplacement est bloquée elle aussi. Le réglage reste accepté dans un thème,
pour une installation sans UCPD, mais n'est pas livré par défaut : écrire une
valeur sans pouvoir la défaire contredirait la garantie centrale du projet.

**L'icône d'un dossier qui a du contenu.** `Shell Icons\3`, l'index vérifié
par la sonde, ne gouverne que le dossier **vide**. Un dossier neuf prend
l'icône du thème et la perd dès son premier fichier : Windows 11 compose
alors une autre image, qui laisse dépasser un bout du contenu, et celle-là
ne passe pas par `Shell Icons`. La substitution est exacte mais partielle.
Ce module est de niveau 2, en HKLM : un `apply` sans élévation ne le rejoue
pas, et le journal le dit.

**« Afficher le bureau » traverse la couche bureau.** Mesuré plutôt que
supposé, après quatre correctifs retirés : le masquage se fait dans le
compositeur, pas dans l'ordre des fenêtres. Détail dans la section de la
couche bureau.

**L'icône du bouton Démarrer.** Sondé : `twinui.pcshell.dll` ne contient
aucune icône PE, et les 27 groupes d'`explorer.exe` sont des vestiges de
Windows 7 et 8. La barre des tâches de Windows 11 est dessinée en XAML. Les
outils qui y parviennent injectent du code dans le processus du shell — ni
réversible, ni compatible avec ce projet.

La dette d'empaquetage est réglée : les chemins d'icônes restent absolus —
Windows n'en accepte pas d'autres — mais ils visent désormais le dossier
d'installation, parce que le thème y est posé à côté de ses ressources. Voir
*Installer et retirer*.

Ce qui reste ouvert, et qui est dit là où ça se pose : le multi-écran pour le
placement automatique des icônes du bureau, et deux captures de ce README qui
datent du 1er novembre.
