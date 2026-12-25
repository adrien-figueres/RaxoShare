'use strict';

/* Mise à jour du serveur : bandeau en haut de l'écran, puis fenêtre avec jauge de progression. */

const CLE_REPORT = 'raxo-maj-reportee';
const ETAPES_MAJ = ['Téléchargement', 'Installation', 'Redémarrage'];
const INTERVALLE_SUIVI = 1000;
const REPONSE_MAXIMALE = 5000;
const DUREE_HABITUELLE = 10 * 60 * 1000;

let bandeauAffiche = '';
let suiviMaj = 0;

// ---------- bandeau ----------
function bandeauVisible()
{
    if (state.updateRunning)
    {
        return true;
    }

    return Boolean(state.updateAvailable) && sessionStorage.getItem(CLE_REPORT) !== state.updateAvailable;
}

function reporterMiseAJour()
{
    sessionStorage.setItem(CLE_REPORT, state.updateAvailable);
    afficherBandeau();
}

/** Appelé à chaque lecture de l'état ; le bandeau n'est reconstruit que s'il change, pour garder le focus. */
function afficherBandeau()
{
    const bandeau = $('bandeau-maj');
    const cle = JSON.stringify([
        bandeauVisible(),
        state.updateRunning,
        state.updateAvailable,
        state.updateCanInstall,
        me.role,
    ]);

    if (cle === bandeauAffiche)
    {
        return;
    }

    bandeauAffiche = cle;
    bandeau.hidden = !bandeauVisible();

    if (bandeau.hidden)
    {
        bandeau.replaceChildren();
        return;
    }

    if (state.updateRunning)
    {
        bandeau.replaceChildren(
            texteBandeau('Mise à jour du serveur en cours', 'Elle continue même si vous changez de page.'),
            el('div', { className: 'actions' }, btn('Voir la progression', ouvrirMiseAJour, true)),
        );

        return;
    }

    bandeau.replaceChildren(
        texteBandeau(`RaxoShare ${state.updateAvailable} est disponible`, conseilBandeau()),
        el('div', { className: 'actions' }, boutonBandeau(), btn('Plus tard', reporterMiseAJour)),
    );
}

function texteBandeau(titre, conseil)
{
    return el(
        'p',
        {},
        el('strong', { textContent: titre }),
        el('small', { textContent: conseil }),
    );
}

function conseilBandeau()
{
    if (!state.updateCanInstall)
    {
        return 'Ce serveur se met à jour à la main.';
    }

    if (!founder())
    {
        return "Un fondateur peut l'installer depuis cette page.";
    }

    return "Le serveur redémarre tout seul. Les launchers se mettront ensuite à jour depuis lui.";
}

function boutonBandeau()
{
    if (!state.updateCanInstall)
    {
        return el('a', { className: 'btn main', href: '#/server', textContent: 'Voir comment faire' });
    }

    if (!founder())
    {
        return null;
    }

    return btn('Mettre à jour', ouvrirMiseAJour, true);
}

// ---------- fenêtre ----------
const ouvrirMiseAJour = guard(async () =>
{
    const fenetre = $('fenetre-maj');
    const maj = await api('/admin/updates');

    fenetre.onclose = arreterSuivi;

    if (maj.running)
    {
        suivreMiseAJour(maj);
    }
    else if (maj.available)
    {
        proposerInstallation(maj);
    }
    else
    {
        toast('RaxoShare est déjà à jour.');
        return;
    }

    if (!fenetre.open)
    {
        fenetre.showModal();
    }
});

function fermerMiseAJour()
{
    $('fenetre-maj').close();
}

function titreMaj(texte)
{
    return el('h2', { id: 'titre-maj', textContent: texte });
}

function proposerInstallation(maj)
{
    $('fenetre-maj').replaceChildren(
        titreMaj(`Installer RaxoShare ${maj.available} ?`),
        el('p', {
            textContent:
                'Le serveur s\'arrête quelques instants, puis redémarre tout seul. Les téléchargements en cours reprendront ensuite.',
        }),
        el(
            'div',
            { className: 'actions' },
            btn('Mettre à jour maintenant', guard(() => lancerInstallation(maj)), true),
            btn('Plus tard', fermerMiseAJour),
        ),
    );
}

async function lancerInstallation(maj)
{
    await api('/admin/updates/install', 'POST');
    suivreMiseAJour(maj);
    await refresh();
}

/** Affiche la jauge et la tient à jour jusqu'à la fin, même pendant que le serveur est arrêté. */
function suivreMiseAJour(maj)
{
    const vue = construireProgression();
    const suivi = {
        numero: ++suiviMaj,
        versionDepart: maj.version,
        debut: Date.now(),
        vue,
    };

    $('fenetre-maj').replaceChildren(...vue.elements);
    montrerEtape(vue, 0, null, 'Préparation…');
    surveiller(suivi);
}

function arreterSuivi()
{
    suiviMaj++;
}

function construireProgression()
{
    const titre = titreMaj('Mise à jour en cours');
    const detail = el('p', { ariaLive: 'polite' });
    const pourcentage = el('strong', { className: 'pourcentage' });
    const remplissage = el('i');
    const jauge = el('div', { className: 'jauge', role: 'progressbar', ariaLabel: 'Avancement' }, remplissage);
    const etapes = ETAPES_MAJ.map((nom) => el('li', { textContent: nom }));
    const conseil = el('p', {
        className: 'conseil',
        textContent: 'Vous pouvez fermer cette fenêtre : la mise à jour continue.',
    });

    return {
        detail,
        pourcentage,
        remplissage,
        jauge,
        etapes,
        conseil,
        elements: [
            titre,
            detail,
            pourcentage,
            jauge,
            el('ol', { className: 'etapes-maj' }, etapes),
            conseil,
            el('div', { className: 'actions' }, btn('Fermer', fermerMiseAJour)),
        ],
    };
}

/** progression : pourcentage réel, ou null quand la durée de l'étape est inconnue. */
function montrerEtape(vue, numero, progression, texte)
{
    const connue = progression !== null && progression !== undefined;

    vue.detail.textContent = texte;
    vue.jauge.classList.toggle('attente', !connue);

    if (connue)
    {
        vue.pourcentage.textContent = `${progression} %`;
        vue.remplissage.style.width = `${progression}%`;
        vue.jauge.setAttribute('aria-valuenow', progression);
    }
    else
    {
        vue.pourcentage.textContent = '';
        vue.remplissage.style.width = '';
        vue.jauge.removeAttribute('aria-valuenow');
    }

    vue.etapes.forEach((etape, position) =>
    {
        etape.classList.toggle('faite', position < numero);
        etape.classList.toggle('active', position === numero);
    });
}

/** Le serveur peut disparaître sans fermer la connexion : la réponse n'est pas attendue indéfiniment. */
function avecDelai(promesse)
{
    const delai = new Promise((_, refuser) =>
    {
        setTimeout(() => refuser(new Error('Sans réponse')), REPONSE_MAXIMALE);
    });

    return Promise.race([promesse, delai]);
}

async function surveiller(suivi)
{
    let termine = false;

    try
    {
        termine = await lireAvancement(suivi);
    }
    catch (erreur)
    {
        if (suivi.numero !== suiviMaj)
        {
            return;
        }

        if (erreur.status === 401)
        {
            fermerMiseAJour();
            return;
        }

        montrerEtape(suivi.vue, 2, null, 'Le serveur redémarre. Cette page le retrouvera toute seule.');
    }

    if (termine || suivi.numero !== suiviMaj)
    {
        return;
    }

    if (Date.now() - suivi.debut > DUREE_HABITUELLE)
    {
        suivi.vue.conseil.textContent =
            "C'est plus long que d'habitude. Si rien ne change, vérifiez que le PC serveur est allumé.";
    }

    setTimeout(() => surveiller(suivi), INTERVALLE_SUIVI);
}

/** Vrai quand il n'y a plus rien à attendre : réussite ou échec. */
async function lireAvancement(suivi)
{
    const informations = await avecDelai(api('/info'));
    let maj;

    if (suivi.numero !== suiviMaj)
    {
        return true;
    }

    if (informations.version !== suivi.versionDepart)
    {
        montrerReussite(informations.version);
        return true;
    }

    maj = await avecDelai(api('/admin/updates'));

    if (suivi.numero !== suiviMaj)
    {
        return true;
    }

    if (!maj.running)
    {
        montrerEchec(maj);
        return true;
    }

    if (maj.step === 'Téléchargement')
    {
        montrerEtape(suivi.vue, 0, maj.progress, 'Téléchargement de la nouvelle version…');
    }
    else if (maj.step === 'Installation')
    {
        montrerEtape(suivi.vue, 1, null, 'Installation des nouveaux fichiers…');
    }
    else
    {
        montrerEtape(suivi.vue, 0, null, 'Préparation…');
    }

    return false;
}

function montrerReussite(version)
{
    $('fenetre-maj').replaceChildren(
        el('div', { className: 'pastille-maj', ariaHidden: 'true' }, icon('M5 12.6 10 17.4 19 7.4')),
        titreMaj('C\'est fait !'),
        el('p', { textContent: `RaxoShare ${version} est installé. Rechargez la page pour en profiter.` }),
        el('div', { className: 'actions' }, btn('Recharger la page', () => location.reload(), true)),
    );
}

function montrerEchec(maj)
{
    const raison = maj.error || "L'installation s'est arrêtée avant la fin.";

    $('fenetre-maj').replaceChildren(
        titreMaj("La mise à jour n'a pas pu se faire"),
        el('p', { textContent: raison }),
        el('p', { textContent: `Votre serveur fonctionne toujours, en version ${maj.version}.` }),
        el(
            'div',
            { className: 'actions' },
            founder() &&
                maj.available &&
                btn('Réessayer', guard(() => lancerInstallation(maj)), true),
            btn('Fermer', fermerMiseAJour),
        ),
    );
}
