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

RaxoShare transforme votre PC en serveur de jeux privé : votre bibliothèque reste chez vous, et vos proches y accèdent depuis leur PC ou leur téléphone.

## ✨ Fonctionnalités

| | |
|---|---|
| 🎮 **Bibliothèque** | Jeux PC, rétro, DOS et arcade, installés en un clic |
| 🕹️ **Émulateurs** | Plus de vingt émulateurs à télécharger depuis le backoffice, chacun chez son projet officiel |
| 🔗 **Comptes de jeux** | Vos jeux Steam, GOG et Epic Games dans le launcher Windows, visibles de vous seul |
| 🛍️ **Store** | Un accueil et un Store à composer soi-même dans l'éditeur |
| 💬 **Communauté** | Profils, forums, messages privés et succès RetroAchievements |
| 📁 **Partage** | Dossiers partagés façon NAS, avec des droits par rôle |
| 📦 **Envois aux PC** | Logiciels déjà configurés, fichiers et réglages envoyés aux launchers depuis le backoffice, même aux PC éteints |
| 🎨 **Thèmes** | Plusieurs ambiances et accueils pour le launcher |
| 🔒 **Sécurité** | TLS 1.3, certificat Let's Encrypt et sauvegardes chiffrées |

## 🏗️ Fonctionnement

```mermaid
flowchart LR
    B["📚 Vos jeux"] --> S(["🖥️ Serveur RaxoShare"])
    S <-->|TLS 1.3| W["🎮 Launcher Windows"]
    S <-->|TLS 1.3| A["📱 App Android"]
    S <-->|TLS 1.3| N["🌐 Site et backoffice"]
```

## 🚀 Installation du serveur

**🪟 Windows** : lancez `RaxoShare-Serveur-Setup.exe` et suivez les étapes.

Les nouvelles versions s'installent ensuite toutes seules, la nuit ; l'heure se règle dans le backoffice. Les launchers et l'app Android, qui ont leurs propres versions, se mettent ensuite à jour depuis le serveur.

**🐳 Docker** : créez un fichier `.env` à la racine du projet :

```ini
# Disque contenant les dossiers Launchbox et Emulateurs
RAXO_LIBRARY=E:
# Noms ou adresses du serveur
RAXO_HOSTS=192.168.1.10
```

```sh
docker compose up -d --build
docker logs raxoshare   # code d'installation et empreinte du certificat
```

Le backoffice s'ouvre ensuite sur `https://<serveur>:8443/admin.html`.

## 🛠️ Développement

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

📖 Architecture, réglages et conventions : [LISEZMOI.md](LISEZMOI.md)

## 📜 Licence

RaxoShare est libre et gratuit, sous licence [AGPL-3.0](LICENSE) : toute version modifiée, distribuée ou proposée en ligne, doit aussi rendre son code public.
