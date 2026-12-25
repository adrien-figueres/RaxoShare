<p align="center">
  <img src="docs/banniere.svg" alt="RaxoShare : vos jeux, sur toutes vos machines" width="100%">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/version-1.000.02-ff7d55?style=flat-square" alt="Version 1.000.02">
  <img src="https://img.shields.io/badge/.NET-10-5a2740?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 10">
  <img src="https://img.shields.io/badge/Launcher-Windows-5a2740?style=flat-square" alt="Launcher Windows">
  <img src="https://img.shields.io/badge/App-Android%2010+-5a2740?style=flat-square&logo=android&logoColor=white" alt="App Android 10 et plus">
  <img src="https://img.shields.io/badge/Serveur-Windows%20%7C%20Docker-5a2740?style=flat-square&logo=docker&logoColor=white" alt="Serveur Windows ou Docker">
  <a href="LICENSE"><img src="https://img.shields.io/badge/Licence-AGPL--3.0-ff7d55?style=flat-square" alt="Licence AGPL-3.0"></a>
</p>

RaxoShare est un serveur de jeux privé à installer sur son propre PC. La bibliothèque reste chez vous, et vos proches y accèdent depuis leur PC ou leur téléphone.

## Ce qu'on y trouve

La bibliothèque regroupe des jeux PC, rétro, DOS et arcade, qui s'installent en un clic. Pour les jeux qui en ont besoin, le backoffice permet de télécharger plus de vingt émulateurs, chacun depuis son projet officiel. Dans le launcher Windows, chacun peut aussi relier ses comptes Steam, GOG et Epic Games, et ces jeux-là ne sont visibles que de lui.

L'accueil et le Store se composent dans un éditeur, et le launcher propose plusieurs thèmes. Côté communauté, il y a des profils, des forums, des messages privés et les succès RetroAchievements.

RaxoShare sert aussi à partager des dossiers, un peu comme un NAS, avec des droits par rôle. Depuis le backoffice, on peut envoyer aux launchers des logiciels déjà configurés, des fichiers et des réglages, même si le PC est éteint à ce moment-là.

Les échanges passent en TLS 1.3, avec un certificat Let's Encrypt, et les sauvegardes sont chiffrées.

## Fonctionnement

```mermaid
flowchart LR
    B["📚 Vos jeux"] --> S(["🖥️ Serveur RaxoShare"])
    S <-->|TLS 1.3| W["🎮 Launcher Windows"]
    S <-->|TLS 1.3| A["📱 App Android"]
    S <-->|TLS 1.3| N["🌐 Site et backoffice"]
```

## Installation du serveur

### Windows

Lancez `RaxoShare-Serveur-Setup.exe` et suivez les étapes.

Les nouvelles versions s'installent ensuite toutes seules pendant la nuit, à une heure réglable dans le backoffice. Les launchers et l'app Android ont leurs propres versions et se mettent à jour depuis le serveur.

### Docker

Créez un fichier `.env` à la racine du projet :

```ini
# Disque contenant les dossiers Launchbox et Emulateurs
RAXO_LIBRARY=E:
# Noms ou adresses du serveur
RAXO_HOSTS=192.168.1.10
```

Puis démarrez le serveur :

```sh
docker compose up -d --build
docker logs raxoshare   # code d'installation et empreinte du certificat
```

Une fois le serveur lancé, le backoffice est accessible sur `https://<serveur>:8443/admin.html`.

## Développement

```powershell
# Construire les installateurs, sans toucher au serveur ni au launcher de ce PC
powershell -ExecutionPolicy Bypass -File Construire.ps1 -SansServeur -SansLauncher

# Lancer les tests
dotnet test RaxoShare.Network/Tests

# Tout vérifier sans rien publier
.\build.cmd -Essai

# Publier la version suivante sur GitHub
.\build.cmd
```

L'architecture, les réglages et les conventions sont expliqués dans [LISEZMOI.md](LISEZMOI.md).

## Licence

RaxoShare est libre et gratuit, sous licence [AGPL-3.0](LICENSE). Si vous en distribuez une version modifiée, ou si vous la proposez en ligne, son code doit aussi être public.
