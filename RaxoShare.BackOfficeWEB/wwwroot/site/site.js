'use strict';

const trouver = (identifiant) => document.getElementById(identifiant);

function afficherAdresse()
{
    let adresse = location.host;

    if (location.port === '8443')
    {
        adresse = location.hostname;
    }

    trouver('adresse').textContent = adresse;
}

function afficherTelechargements(informations)
{
    trouver('dl').hidden = !informations.hasInstaller;
    trouver('absent').hidden = informations.hasInstaller;
    trouver('apk').hidden = !informations.hasAndroid;

    if (informations.hasInstaller)
    {
        trouver('version').textContent = `Windows 11, version ${informations.launcherVersion}`;
    }

    if (informations.hasAndroid)
    {
        trouver('version-android').textContent = `Android, version ${informations.androidVersion}`;
    }
}

function afficherAccueil(informations)
{
    const morceaux = [];

    if (informations.name && informations.name !== 'RaxoShare')
    {
        morceaux.push(informations.name);
    }

    if (informations.welcome)
    {
        morceaux.push(informations.welcome);
    }

    if (morceaux.length > 0)
    {
        trouver('accueil').textContent = morceaux.join(' : ');
        trouver('accueil').hidden = false;
    }
}

async function chargerInformations()
{
    try
    {
        const reponse = await fetch('/api/info');
        const informations = await reponse.json();

        afficherTelechargements(informations);
        afficherAccueil(informations);
    }
    catch (erreur)
    {
        console.warn('Informations du serveur indisponibles.', erreur);
    }
}

afficherAdresse();
chargerInformations();
