# RaxoShare

| Répertoire | Rôle |
|---|---|
| `RaxoShare.Commun` | Objets échangés entre le serveur et les clients, classés par sujet (`Comptes`, `Communaute`, `Jeux`, `Repertoires`, `Vitrine`…) |
| `RaxoShare.Network/Serveur` | Serveur ASP.NET Core : routes de l'API (`Routes`), membres, bibliothèque, visuels, domaine, sauvegardes |
| `RaxoShare.Network/Client` | Connexion au serveur, installation et lancement des jeux, commandes à distance |
| `RaxoShare.Network/Tests` | Tests de bout en bout du client et du serveur |
| `RaxoShare.BackOfficeWEB` | Pages servies par le serveur : `site` (vitrine), `backoffice`, `editeur` (accueil et Store), `android`, `commun` |
| `RaxoShare.LauncherClient/Windows` | Launcher Windows (Avalonia) : `Fenetre`, `Pages`, `Accueils`, `Themes`, `Visuels` |
| `RaxoShare.LauncherClient/Android` | App Android |
| `RaxoShare.Setup/Assistant` | Installateur du serveur : parcours étape par étape, service Windows, compte administrateur (Avalonia) |
| `RaxoShare.Setup/Paquets` | Paquets .msi du launcher et du serveur |
| `RaxoShare.Setup/Outils` | Mise à jour du launcher de ce PC, passage de Docker au service, images des installateurs |

Conventions : un espace de noms par projet (`RaxoShare.Network.Serveur`…), une classe par fichier du même nom. Les petits types échangés sont groupés par sujet dans `RaxoShare.Commun`. Leurs propriétés gardent leur nom anglais : ce sont les champs JSON lus par les launchers déjà installés et par les fichiers de données.

Hors du code, à ne pas supprimer : `sauvegardes`, `stockage`, `jeux`, `signature` (clé Android) et `.env`. `releases` contient les installateurs construits.

- Publier une version : `build.cmd` (build suivant), `build.cmd mineure`, `build.cmd majeure` ou `build.cmd 0.18.0`. Contrôle les outils et les paquets NuGet, change la version, compile, teste, construit les installateurs, demande confirmation, puis fait le commit de **tous** les fichiers modifiés, l'envoi sur `main` et la release GitHub. `-Message "…"` : texte du commit et de la release. `-Essai` : construit et teste sans rien publier. En cas d'échec avant le commit, le numéro précédent est rétabli ; après, `build.cmd reprendre` termine la publication. Le script est `RaxoShare.Setup/Outils/Publier.ps1`.
- Tout construire et démarrer sur ce PC, sans publier : `powershell -ExecutionPolicy Bypass -File Construire.ps1`. Met aussi à jour le launcher installé dans `%LOCALAPPDATA%\Programs\RaxoShare`, même avec `-SansServeur`. Pour une construction d'essai : `-SansServeur -SansLauncher`.
- Version : majeure sur 2 chiffres, mineure sur 3, build sur 3 (`00.017.001`). Elle se change dans `Directory.Build.props`, écrite sans zéros devant (`0.17.1`) ; `VersionRaxo.cs` et `build.gradle` ajoutent les zéros à l'affichage. `build.cmd` la change et la reporte dans `compose.yaml` et le badge de `README.md`. La mineure s'arrête à 255, limite de Windows Installer.
- Sons de démarrage et de capture : générés par `RaxoShare.LauncherClient/Outils/sons.py` (copier aussi `demarrage.wav` dans `RaxoShare.BackOfficeWEB/wwwroot/android`)
- Apparence : `commun/raxo.css` (couleurs, boîtes 3D), `commun/bureau.css` (dock, pages) et `commun/visuels.css` (étagères, accueil, Store) pour le web ; `Ambiance.cs` (couleur d'ambiance), `Boite3D.cs` et `Etagere.cs` pour le launcher. Les dimensions des boîtiers par console sont dans `commun/raxo.css`, `commun/visuels.js` et `Boite3D.cs` : modifier les trois ensemble. Polices Fredoka et Nunito (licence OFL, incluse).
- Répertoires du launcher : un par type de contenu (`RepertoiresLocaux.cs`), choisis dans les réglages (`CarteRepertoires.cs`). `GestionnaireJeux.cs` retient l'endroit de chaque jeu et émulateur dans `raxoshare.json` : changer de répertoire ne touche pas à ce qui est installé. Les jeux DOS et d'arcade des dossiers partagés restent dans le dossier principal.
- Notifications Windows : `VeilleNouveautes.cs` compare le serveur à ce qui a déjà été annoncé (`notifications.json`, à côté des réglages du launcher), `SessionLauncher.cs` l'interroge toutes les 10 secondes (30 pour les forums, une minute pour le catalogue), `NotificationsWindows.cs` affiche. Fenêtre au premier plan : un bandeau interne à la place. Pour ajouter un type : une entrée dans `TypesNouveaute.All` (son interrupteur apparaît dans les réglages) et sa page dans `Bureau.Open`. Le launcher doit être ouvert, au moins dans la zone de notification.
- Thèmes du launcher : `ThemeLauncher.cs` (couleurs, polices, options), `Decors.cs` (décors), `CadreNavigation.cs` et `Navigation.axaml` (navigation), `Accueils.cs` (accueils), `PageThemes.cs` (choix et miniatures). Pour en ajouter un : une entrée dans `ThemeLauncher.All` et son identifiant dans `RaxoShare.Commun/Communaute/ThemesDisponibles.cs`. Le choix est enregistré dans le compte. Dans les pages, utiliser `Ui.R`, `Ui.Veil` et les couleurs de `Ui`, jamais de couleur en dur. Polices des thèmes : Press Start 2P, Pacifico, Racing Sans One et Almendra (licence OFL, incluse).
- Icône et images des installateurs : `python RaxoShare.Setup/Outils/images.py`
- Tests : `dotnet test RaxoShare.Network/Tests`
- Installer le serveur sur un PC : `releases/RaxoShare-Serveur-Setup.exe`. Il embarque `RaxoShare-Serveur.msi`, crée le service `RaxoShareServer` (compte SERVICE LOCAL) et oblige à créer un administrateur. Le relancer met à jour le serveur.
- Passer de Docker au service Windows sur ce PC : `powershell -ExecutionPolicy Bypass -File RaxoShare.Setup/Outils/Passer-Au-Service.ps1` (reprend comptes, profils et certificat).
- Site : `/` est la vitrine (`index.html`, `site/*`), `/admin.html` le backoffice (`backoffice/*`, `commun/administration.js`, `commun/interface.js`). `app.html` n'est servi qu'à l'app Android, qui l'affiche.
- Données : `raxoshare.json` (comptes, profils), `communaute.json` (forums, messages privés, signalements), `reglages.json` (réglages du backoffice), `vitrine.json` (accueil et Store), `media`, `sauvegardes`. La clé du certificat (`server.pfx`) n'est jamais mise dans les sauvegardes.
- Emplacements : `ConfigurationServeur.cs`. Les launchers reçoivent toujours des chemins en `Emulateurs/` ou `Jeux/`, quel que soit le vrai dossier sur le serveur.
- Backoffice, page « Configuration » : elle reprend les étapes de l'installateur. Tout nouveau réglage ajouté à `RaxoShare.Setup/Assistant` doit aussi y figurer (`setupPage` dans `backoffice/backoffice.js`).
- Nom de domaine : `ServiceDomaine.cs` met à jour l'adresse publique (toutes les 5 minutes si elle change), demande le certificat à Let's Encrypt (`ClientAcme.cs`) et le renouvelle au dernier tiers de sa durée. Fournisseurs : `FournisseurDns.cs` (Cloudflare, OVH, Gandi, DuckDNS ; « Autre » prouve le domaine par le port 80). Le certificat du domaine n'est servi que pour ce nom : les launchers qui ont vérifié l'empreinte par l'adresse locale gardent l'ancien.
- Secrets : `secrets.dat` (clés du fournisseur, compte Let's Encrypt, clé des sauvegardes), chiffré par Windows pour ce PC et exclu des sauvegardes, comme `domaine.pfx`.
- Sauvegardes chiffrées : `.raxo`, un .zip en AES-256-GCM (`FichierChiffre.cs`).
- Accès depuis internet : backoffice et invités peuvent être limités au réseau local (`ReseauLocal.cs`). Sans effet sous Docker, qui masque l'adresse des appareils.
- Essai du certificat : lancer Pebble (serveur d'essai de Let's Encrypt), puis les tests avec `RAXO_PEBBLE` et `RAXO_PEBBLE_DNS`. `RAXO_ACME` change d'autorité.
- Empreinte et code d'installation : `docker logs raxoshare`
- Réglages (`.env`) : `RAXO_LIBRARY` = disque contenant `Launchbox` et `Emulateurs` ; `RAXO_HOSTS` = noms du certificat ; `RAXO_PORT` = port (8443 par défaut), à appliquer par `docker compose up -d`.
- Dossiers et fichiers partagés : une seule page du backoffice (`backoffice/contenu.js`). Les dossiers de la bibliothèque (jeux, émulateurs, images, vidéos, notices) et ceux ajoutés à la main sont tous des partages, ouverts à tout le monde d'office (`DossiersPartages` dans `ConfigurationServeur.cs`). Ne disparaît que ce qui est masqué, supprimé, ou réservé à certains rôles. Les dossiers de type « Jeux » ouverts à tous alimentent la bibliothèque (`DossiersDeJeux`, `DossierJeuxPc.cs`).
- Partage façon NAS : `GestionnaireRepertoires.cs` contrôle les droits et les chemins, `RoutesRepertoires.cs` porte les routes. Avec Docker, les répertoires neufs vont dans `stockage` (variable `RAXO_STORAGE` de `.env` pour un autre dossier) ; un dossier existant doit d'abord être ajouté aux `volumes` de `compose.yaml`.
- Jeux PC des dossiers partagés : `DossierJeuxPc.cs` reconnaît un jeu par sous-dossier et choisit son programme, `LecteurProgramme.cs` lit titre et icône sans rien exécuter, `JaquettesDessinees.cs` dessine les jaquettes manquantes (dans `jaquettes` des données). Corrections dans le backoffice, en ouvrant le dossier. Avec Docker : `RAXO_JEUX=D:/Jeux` dans `.env`, puis choisir `/jeux`.
- Masquer ou supprimer du contenu : `GestionnaireContenu.cs`, dans la même page du backoffice. Les masques sont dans `reglages.json` (`Hidden`). Une suppression passe par un inventaire, valable dix minutes, puis un mot à écrire ; elle ne suit aucun lien et ne touche jamais aux fiches de LaunchBox. `RAXO_ACCES=ro` dans `.env` remet le contenu en lecture seule.
- Objets 3D des dossiers : dimensions dans `commun/repertoires.css` et `ObjetsRepertoires.cs`, à modifier ensemble.
- Accueil et Store du launcher : composés dans l'éditeur `/vitrine.html` (administrateurs). `ServiceVitrine.cs` (serveur) garde le brouillon, la version publiée, les annonces et les tendances dans `vitrine.json`, les images envoyées dans `vitrine`, et ne donne à chacun que ce que son rôle permet de voir. `editeur/blocs.js` (aperçu) et `PageBlocs.cs` (launcher) dessinent les mêmes blocs, `editeur/elements.js` et `ConstructeurElements.cs` les éléments libres (textes, boutons, images) : modifier les deux ensemble. La disposition d'origine est dans `RaxoShare.Commun/Vitrine/ElementsLibres.cs`.
- API Externe : une seule page du backoffice (`externalPage` dans `backoffice/services.js`) pour les visuels, les émulateurs, RetroAchievements et LEDBlinky.
- Visuels externes : `ServiceVisuels.cs`. Rien n'est contacté tant qu'un fondateur n'a pas connecté un service. Les clés sont dans `services-visuels.json` des données, hors des sauvegardes ; les images dans `visuels`.
- Services : `GestionnaireEmulateurs.cs` installe DOSBox Staging et MAME depuis leurs dépôts GitHub officiels, après contrôle SHA-256, dans `emulateurs` des données ; le serveur ne les exécute jamais. `ServiceRetroAchievements.cs` : succès RetroAchievements (clé dans `retroachievements.json`, hors des sauvegardes). `EmuMovies.cs` : visuels par leur API 3. Côté launcher : `LanceurEmulateurs.cs` (jeux des répertoires) et `LedBlinky.cs`.
- Réglages des émulateurs : un administrateur les partage depuis les réglages du launcher (`CarteEmulateurs.cs`) ; ils sont posés à l'installation d'un jeu, seulement si l'émulateur n'a jamais été réglé sur le PC. `ReglagesEmulateurs.cs` connaît les émulateurs qui rangent leurs réglages dans le profil Windows (PCSX2, DuckStation, Dolphin, PPSSPP, Azahar, Eden), retire comptes, jetons et chemins du PC avant l'envoi, et adapte les chemins à l'arrivée. Les autres gardent leurs réglages dans leur dossier, déjà copié. Côté serveur : `DepotReglagesEmulateurs.cs`, dans `reglages-emulateurs.json` des données (hors des sauvegardes : il suffit de partager à nouveau). Envoi automatique : `PartageReglages.cs`, activé par PC dans la même carte, compare chaque minute les réglages au dernier envoi (`reglages-envoyes.json`, à côté des réglages du launcher) ; des réglages retirés du serveur ne repartent que par un partage à la main.
- Jeux DOS : `config -securemode` est envoyé juste après le montage du jeu, pour qu'il n'atteigne aucun autre dossier du PC. Ne pas le retirer ni le déplacer : l'option `--securemode` seule ne suffit pas.
- Rôles : le compte créé à l'installation est fondateur. Backoffice : `https://serveur:8443/admin.html`. Les droits sont vérifiés dans `DepotMembres.Administration.cs`. Les rôles créés dans le backoffice (`DepotMembres.Roles.cs`) ont un nom, une couleur et une icône (`IconesRole`), et reprennent les droits d'un rôle d'origine : `Compte.Role` garde ce niveau, seul contrôlé.
- Base de données : `DepotMembres.Base.cs` et `backoffice/base.js` (comptes, machines, temps de jeu, messages privés à supprimer sans les lire, journal).

| Droit | Fondateur | Administrateur | Modérateur |
|---|---|---|---|
| Retirer une capture ou un élément de profil | oui | oui | oui |
| Suspendre un compte | oui | oui | 24 h au maximum |
| Traiter les signalements, épingler, fermer ou supprimer un sujet | oui | oui | oui |
| Backoffice, accueil et Store, annonces, journal, code d'invitation, forums, lancer une sauvegarde | oui | oui | non |
| Créer un compte, remplacer un mot de passe | oui | oui | non |
| Lever une suspension, supprimer un compte | oui | oui | non |
| Donner un rôle | tous | modérateur, membre | non |
| Modifier un compte, son temps de jeu, ses machines | oui | oui | non |
| Créer, modifier ou supprimer un rôle ; vider les messages privés ou le journal | oui | non | non |
| Masquer un contenu | oui | oui | non |
| Supprimer définitivement un contenu | oui | non | non |
| Régler l'accès des invités, les dossiers partagés, les services de visuels, le réseau, les sauvegardes ; restaurer | oui | non | non |

Chacun n'agit que sur les comptes de rang inférieur ; un fondateur agit sur tous les comptes sauf le sien.

- Certificat personnel : variables `RAXO_CERT` (fichier .pfx) et `RAXO_CERT_PASSWORD`.
- Chiffrement : TLS 1.3 obligatoire. `RAXO_TLS12=true` dans `.env` (ou la page Serveur du backoffice, même sous Docker) accepte aussi TLS 1.2 pour un appareil ancien, mais le certificat (nom et adresse du serveur) devient alors lisible sur le réseau.
- Nom du serveur : le launcher ne l'annonce jamais en clair au début d'une connexion (SNI). Il envoie `ReglagesDomaine.NeutralName`, que `ServiceDomaine.cs` associe au certificat du domaine, puis compare lui-même le vrai nom au certificat reçu. Un navigateur et l'app Android annoncent toujours le nom ; par l'adresse IP, rien n'est annoncé. Avec un certificat de domaine, mettre à jour le serveur avant les launchers.
- Reste visible d'un observateur du réseau, quel que soit le réglage : adresses IP, port, volume et moment des échanges, et recherche DNS du nom de domaine. La preuve par le port 80 (fournisseur « Autre ») est en HTTP, imposé par Let's Encrypt ; elle ne contient aucun secret.
- Saisies : aucune base SQL, les données sont des fichiers JSON. `TestsInjection.cs` découvre toutes les routes et envoie des textes hostiles dans chaque champ ; une route qui arrête le serveur ou contacte un autre site doit être ajoutée à `Ecartees`.
