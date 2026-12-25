'use strict';

/* Backoffice, page Envois aux PC : logiciels déjà configurés, fichiers et réglages, distribués aux launchers. Un PC éteint les reçoit à sa prochaine connexion. */
const ICONE_ENVOIS = 'M4 14.4v4.2A1.4 1.4 0 0 0 5.4 20h13.2a1.4 1.4 0 0 0 1.4-1.4v-4.2M12 4v11.4M7.6 11l4.4 4.4 4.4-4.4';

const TYPES_ENVOI = {
    software: 'Logiciel',
    files: 'Fichiers',
    settings: 'Réglages',
};

const DESTINATIONS_ENVOI = [
    ['documents', 'Fichiers'],
    ['images', 'Images'],
    ['videos', 'Vidéos'],
    ['music', 'Musique'],
];

const NOMS_THEMES = {
    raxo: 'RaxoShare',
    aurora: 'Aurora',
    lames: 'Lames',
    xmb: 'XMB',
    chaines: 'Chaînes',
    blocs: 'Monde des blocs',
    vitesse: 'Zone émeraude',
    vice: 'Néons de Vice',
    legende: 'Parchemin',
    clair: 'Clair',
    nuit: 'Nuit',
    terminal: 'Terminal',
};

/** Texte et couleur de chaque état d'un envoi sur un PC. */
const ETATS_ENVOI = {
    pending: ['En attente du PC', 'muted'],
    waiting: ["Attend l'accord de l'utilisateur", 'attention'],
    running: ['Réception en cours', 'attention'],
    done: ['Reçu', 'on'],
    failed: ['Échec', 'bad'],
    refused: ["Refusé par l'utilisateur", 'bad'],
    removed: ["Retiré par l'utilisateur", 'muted'],
};

const DELAI_SUIVI_ENVOI = 3000;
const MAX_FICHIERS_AFFICHES = 100;

const cheminEnvoi = (id) => '/admin/deployments/' + id;

// ---------- liste ----------
function resumerEnvoi(envoi)
{
    const parties = [TYPES_ENVOI[envoi.kind]];

    if (envoi.kind !== 'settings')
    {
        parties.push(plural(envoi.fileCount, 'fichier', 'fichiers'), size(envoi.size));
    }

    if (envoi.users)
    {
        parties.push('pour ' + plural(envoi.users.length, 'personne', 'personnes'));
    }
    else
    {
        parties.push('pour tout le monde');
    }

    return parties.join(', ');
}

function resumerSuivi(envoi)
{
    const recus = envoi.devices.filter((suivi) => suivi.state === 'done').length;
    const echecs = envoi.devices.filter((suivi) => suivi.state === 'failed').length;
    let texte;

    if (!envoi.version)
    {
        return 'Brouillon, jamais envoyé';
    }

    texte = `Reçu par ${recus} PC sur ${envoi.devices.length}`;

    if (echecs)
    {
        texte += `, ${plural(echecs, 'échec', 'échecs')}`;
    }

    if (!envoi.published)
    {
        texte += '. Distribution arrêtée';
    }

    return texte;
}

function ligneEnvoi(envoi)
{
    return el(
        'div',
        { className: 'ligne' },
        el(
            'div',
            {},
            el('strong', { textContent: envoi.title }),
            el('small', { textContent: resumerEnvoi(envoi) }),
            el('small', { textContent: resumerSuivi(envoi) }),
        ),
        el('div', { className: 'actions' }, el('a', { className: 'btn', href: '#/envois/' + envoi.id, textContent: 'Ouvrir' })),
    );
}

async function envoisPage(id, genre)
{
    let espace;
    let envoi;

    if (id === 'nouveau' && Object.hasOwn(TYPES_ENVOI, genre || ''))
    {
        espace = await api('/admin/deployments');

        return pageEnvoi(espace, nouvelEnvoi(genre));
    }

    if (id)
    {
        [espace, envoi] = await Promise.all([api('/admin/deployments'), api(cheminEnvoi(encodeURIComponent(id)))]);

        return pageEnvoi(espace, envoi);
    }

    espace = await api('/admin/deployments');

    return listeEnvois(espace);
}

function listeEnvois(espace)
{
    const nouveau = (genre, texte) =>
        el('a', { className: 'btn main', href: '#/envois/nouveau/' + genre, textContent: texte });

    let liste = el('p', { className: 'empty', textContent: "Aucun envoi pour l'instant." });

    if (espace.deployments.length)
    {
        liste = el('div', { className: 'lignes' }, espace.deployments.map(ligneEnvoi));
    }

    return [
        el('h1', { textContent: 'Envois aux PC' }),
        el('p', {
            className: 'muted',
            textContent:
                "Envoyez un logiciel déjà configuré, des fichiers ou des réglages aux launchers Windows de vos membres. Un PC en ligne les reçoit aussitôt, un PC éteint à sa prochaine connexion. Un logiciel reçu n'est jamais lancé tout seul.",
        }),
        locked(),
        founder() &&
            el(
                'div',
                { className: 'actions' },
                nouveau('software', 'Envoyer un logiciel'),
                nouveau('files', 'Envoyer des fichiers'),
                nouveau('settings', 'Envoyer des réglages'),
            ),
        liste,
    ];
}

// ---------- un envoi ----------
function nouvelEnvoi(genre)
{
    return {
        id: null,
        title: '',
        description: '',
        kind: genre,
        destination: 'documents',
        program: null,
        replace: false,
        settings: null,
        users: null,
        published: false,
        version: 0,
        programs: [],
        files: [],
        devices: [],
    };
}

function listeChoix(choix, valeur, nom)
{
    const liste = el(
        'select',
        { ariaLabel: nom },
        choix.map(([value, textContent]) => el('option', { value, textContent })),
    );

    liste.value = valeur;

    return liste;
}

/** Tout le monde, ou des personnes choisies. lire renvoie null pour tout le monde. */
function choixDestinataires(espace, envoi)
{
    const choisis = new Set(envoi.users || []);
    let cible = 'tous';

    if (envoi.users)
    {
        cible = 'choix';
    }

    const portee = listeChoix(
        [
            ['tous', 'Tous les membres, futurs compris'],
            ['choix', 'Des membres choisis'],
        ],
        cible,
        'Destinataires',
    );

    const cocher = (membre, choisi) =>
    {
        if (choisi)
        {
            choisis.add(membre.id);
        }
        else
        {
            choisis.delete(membre.id);
        }
    };

    const personnes = el(
        'div',
        { className: 'choix-consoles' },
        espace.users.map((membre) =>
            check(`${membre.name} (${membre.devices} PC)`, choisis.has(membre.id), (evenement) =>
                cocher(membre, evenement.target.checked),
            ),
        ),
    );

    const adapter = () => (personnes.hidden = portee.value === 'tous');

    portee.onchange = adapter;
    adapter();

    return {
        champs: [field('Destinataires', portee), personnes],
        lire: () =>
        {
            if (portee.value === 'tous')
            {
                return null;
            }

            return [...choisis];
        },
    };
}

const ouiNon = (valeur) =>
{
    if (valeur === null || valeur === undefined)
    {
        return '';
    }

    return String(valeur);
};

const lireOuiNon = (liste) =>
{
    if (liste.value === '')
    {
        return null;
    }

    return liste.value === 'true';
};

function choixReglages(espace, envoi)
{
    const actuels = envoi.settings || {};
    const emulateurs = new Set(actuels.emulators || []);

    const interrupteur = (valeur, nom) =>
        listeChoix(
            [
                ['', 'Ne pas changer'],
                ['true', 'Activer'],
                ['false', 'Désactiver'],
            ],
            ouiNon(valeur),
            nom,
        );

    const theme = listeChoix(
        [['', 'Ne pas changer'], ...espace.themes.map((id) => [id, NOMS_THEMES[id] || id])],
        actuels.theme || '',
        'Thème',
    );

    const son = interrupteur(actuels.sound, 'Mélodie au démarrage');
    const pleinEcran = interrupteur(actuels.fullscreen, 'Plein écran');
    const misesAJour = interrupteur(actuels.autoUpdate, 'Mises à jour automatiques');

    const cocher = (emulateur, choisi) =>
    {
        if (choisi)
        {
            emulateurs.add(emulateur.id);
        }
        else
        {
            emulateurs.delete(emulateur.id);
        }
    };

    let liste = el('p', {
        className: 'muted',
        textContent:
            "Aucun réglage d'émulateur n'est partagé. Partagez d'abord les vôtres depuis le launcher : Réglages, puis Réglages des émulateurs.",
    });

    if (espace.emulators.length)
    {
        liste = el(
            'div',
            { className: 'choix-consoles' },
            espace.emulators.map((emulateur) =>
                check(emulateur.title, emulateurs.has(emulateur.id), (evenement) =>
                    cocher(emulateur, evenement.target.checked),
                ),
            ),
        );
    }

    return {
        champs: [
            field('Thème du launcher', theme),
            field('Mélodie au démarrage', son),
            field('Plein écran', pleinEcran),
            field('Mises à jour automatiques du launcher', misesAJour),
            el(
                'div',
                { className: 'champ' },
                el('span', { textContent: 'Émulateurs à régler comme les vôtres' }),
                liste,
                el('small', {
                    className: 'muted',
                    textContent:
                        "Les réglages actuels de l'utilisateur sont remplacés ; une copie est gardée à côté. Un émulateur absent du PC est ignoré.",
                }),
            ),
        ],
        lire: () => ({
            theme: theme.value || null,
            sound: lireOuiNon(son),
            fullscreen: lireOuiNon(pleinEcran),
            autoUpdate: lireOuiNon(misesAJour),
            emulators: [...emulateurs],
        }),
    };
}

function choixFichiers(envoi)
{
    const programme = listeChoix(
        [['', 'Aucun : montrer seulement le dossier'], ...envoi.programs.map((chemin) => [chemin, chemin])],
        envoi.program || '',
        'Programme à lancer',
    );

    const destination = listeChoix(DESTINATIONS_ENVOI, envoi.destination, 'Répertoire de destination');
    const champs = [];
    let remplacer = envoi.replace;

    // Premier dépôt : le programme le moins enfoui est presque toujours le bon.
    if (!envoi.program && !envoi.version && envoi.programs.length)
    {
        programme.value = [...envoi.programs].sort(
            (premier, second) => premier.split('/').length - second.split('/').length,
        )[0];
    }

    destination.disabled = envoi.version > 0;

    if (envoi.kind === 'files')
    {
        champs.push(field('Répertoire du launcher où les ranger', destination));
    }
    else if (envoi.id)
    {
        champs.push(field('Programme proposé par le bouton « Lancer »', programme));
    }

    champs.push(
        check('Remplacer aussi les fichiers modifiés par les utilisateurs', remplacer, (evenement) =>
        {
            remplacer = evenement.target.checked;
        }),
        el('small', {
            className: 'muted',
            textContent:
                "Sert quand vous envoyez une nouvelle version. Décoché : les réglages et sauvegardes que l'utilisateur a changés sont conservés. Coché : ils sont remplacés, avec une copie en .raxo-avant.",
        }),
    );

    return {
        champs,
        lire: () => ({ program: programme.value || null, destination: destination.value, replace: remplacer }),
    };
}

function pageEnvoi(espace, envoi)
{
    const reglages = envoi.kind === 'settings';
    const titre = el('input', { value: envoi.title, maxLength: 80, required: true });
    const message = el('textarea', { value: envoi.description, maxLength: 500 });
    const destinataires = choixDestinataires(espace, envoi);
    const suivi = el('section', {});
    let contenu;
    let texteTitre = envoi.title;

    if (reglages)
    {
        contenu = choixReglages(espace, envoi);
    }
    else
    {
        contenu = choixFichiers(envoi);
    }

    if (!envoi.id)
    {
        texteTitre = `Nouvel envoi : ${TYPES_ENVOI[envoi.kind].toLowerCase()}`;
    }

    const lire = () =>
    {
        const valeurs = {
            title: titre.value,
            description: message.value,
            kind: envoi.kind,
            users: destinataires.lire(),
            replace: false,
        };

        if (reglages)
        {
            valeurs.settings = contenu.lire();
        }
        else
        {
            Object.assign(valeurs, contenu.lire());
        }

        return valeurs;
    };

    const enregistrer = () => api(cheminEnvoi(envoi.id), 'PUT', lire());

    const creer = async () =>
    {
        const cree = await api('/admin/deployments', 'POST', lire());

        location.hash = '#/envois/' + cree.id;
    };

    const envoyer = async () =>
    {
        const valeurs = lire();
        const vises = espace.users.filter((membre) => !valeurs.users || valeurs.users.includes(membre.id));
        const nombre = vises.reduce((total, membre) => total + membre.devices, 0);

        const accepte = await ask(
            `Envoyer « ${valeurs.title} » sur ${nombre} PC ? Ceux qui sont en ligne le recevront aussitôt, les autres à leur prochaine connexion.`,
            'Envoyer',
        );

        if (!accepte)
        {
            return;
        }

        await enregistrer();

        try
        {
            await api(cheminEnvoi(envoi.id) + '/send', 'POST');
            toast('Envoi lancé.');
        }
        finally
        {
            await route(true);
        }
    };

    const formulaire = el(
        'form',
        { className: 'panel' },
        el('h2', { textContent: 'Contenu et destinataires' }),
        field('Nom', titre),
        field("Message à l'utilisateur, facultatif", message),
        contenu.champs,
        destinataires.champs,
        founder() && el('div', { className: 'actions' }, boutonsFormulaire(envoi)),
    );

    formulaire.onsubmit = guard(async (evenement) =>
    {
        evenement.preventDefault();

        if (!envoi.id)
        {
            await creer();
        }
        else if (evenement.submitter?.value === 'envoyer')
        {
            await envoyer();
        }
        else
        {
            await enregistrer();
            toast('Brouillon enregistré.');
            await route(true);
        }
    });

    if (!founder())
    {
        formulaire.querySelectorAll('input, select, textarea').forEach((champ) => (champ.disabled = true));
    }

    if (envoi.version)
    {
        dessinerSuivi(suivi, envoi);
        suivreEnvoi(suivi, envoi);
    }

    return [
        el('a', { className: 'btn', href: '#/envois', textContent: 'Tous les envois' }),
        el('h1', { textContent: texteTitre }),
        locked(),
        envoi.version > 0 &&
            !envoi.published &&
            el('p', {
                className: 'attention',
                textContent:
                    "La distribution est arrêtée : les PC gardent ce qu'ils ont déjà. Envoyez de nouveau pour la reprendre.",
            }),
        el('div', { className: 'form' }, envoi.id && !reglages && panneauFichiers(envoi, enregistrer), formulaire),
        envoi.version > 0 && suivi,
        founder() && envoi.id && el('div', { className: 'actions' }, boutonsEnvoi(envoi)),
    ];
}

function boutonsFormulaire(envoi)
{
    if (!envoi.id)
    {
        let texte = 'Continuer : ajouter les fichiers';

        if (envoi.kind === 'settings')
        {
            texte = 'Continuer';
        }

        return [el('button', { className: 'btn main', textContent: texte })];
    }

    const envoyer = el('button', {
        className: 'btn main',
        value: 'envoyer',
        textContent: envoi.version ? 'Envoyer la nouvelle version' : 'Envoyer sur les PC',
    });

    envoyer.disabled = envoi.kind !== 'settings' && !envoi.files.length;

    return [envoyer, el('button', { className: 'btn', textContent: 'Enregistrer sans envoyer' })];
}

function boutonsEnvoi(envoi)
{
    const chemin = cheminEnvoi(envoi.id);

    return [
        envoi.published &&
            btn(
                'Arrêter la distribution',
                act(
                    'Distribution arrêtée.',
                    () => api(chemin + '/pause', 'POST'),
                    "Arrêter la distribution ? Les PC qui n'ont encore rien reçu ne recevront rien. Les autres gardent leurs fichiers.",
                ),
            ),
        btn(
            'Supprimer cet envoi',
            guard(async () =>
            {
                const question = `Supprimer « ${envoi.title} » du serveur ? Les PC qui l'ont déjà reçu gardent leurs fichiers.`;

                if (!(await ask(question, 'Supprimer')))
                {
                    return;
                }

                await api(chemin, 'DELETE');
                toast('Envoi supprimé.');
                location.hash = '#/envois';
            }),
        ),
    ];
}

// ---------- fichiers ----------
/** Regroupe les fichiers par premier dossier : un logiciel en contient des milliers. */
function regrouperFichiers(fichiers)
{
    const groupes = new Map();

    for (const fichier of fichiers)
    {
        const nom = fichier.path.split('/')[0];
        const groupe = groupes.get(nom) || { nom, nombre: 0, taille: 0, dossier: fichier.path.includes('/') };

        groupe.nombre++;
        groupe.taille += fichier.size;
        groupes.set(nom, groupe);
    }

    return [...groupes.values()];
}

function ligneFichiers(envoi, groupe)
{
    let details = size(groupe.taille);

    if (groupe.dossier)
    {
        details = `Dossier, ${plural(groupe.nombre, 'fichier', 'fichiers')}, ${details}`;
    }

    return el(
        'div',
        { className: 'fichier-envoi' },
        el('div', {}, el('strong', { textContent: groupe.nom }), el('small', { textContent: details })),
        founder() &&
            btn(
                'Retirer',
                act('Retiré de cet envoi.', () =>
                    api(`${cheminEnvoi(envoi.id)}/file?path=${encodeURIComponent(groupe.nom)}`, 'DELETE'),
                ),
            ),
    );
}

function panneauFichiers(envoi, enregistrer)
{
    const groupes = regrouperFichiers(envoi.files);
    const avancement = el('div', { className: 'envoi', hidden: true });

    // Le formulaire est enregistré d'abord : la page est redessinée après le dépôt.
    const deposer = guard(async (liste) =>
    {
        await enregistrer();
        await deposerFichiers(envoi, liste, avancement);
    });

    const choisir = (proprietes, lire) =>
    {
        const saisie = el('input', { type: 'file', ...proprietes });

        saisie.onchange = () =>
        {
            if (saisie.files.length)
            {
                deposer(lire(saisie.files));
            }
        };

        saisie.click();
    };

    const simples = (fichiers) => [...fichiers].map((file) => ({ file, dir: '' }));
    const archives = (fichiers) => [...fichiers].map((file) => ({ file, dir: '', ouvrir: true }));

    const panneau = el(
        'section',
        { className: 'panel depot' },
        el('h2', { textContent: 'Fichiers' }),
        el('p', {
            className: 'muted',
            textContent:
                'Déposez ici des fichiers ou un dossier entier. Pour un logiciel, prenez une version portable : le dossier complet, réglages compris.',
        }),
        groupes.slice(0, MAX_FICHIERS_AFFICHES).map((groupe) => ligneFichiers(envoi, groupe)),
        groupes.length > MAX_FICHIERS_AFFICHES &&
            el('p', {
                className: 'muted',
                textContent: `Et ${groupes.length - MAX_FICHIERS_AFFICHES} autres éléments.`,
            }),
        avancement,
        founder() &&
            el(
                'div',
                { className: 'actions' },
                btn('Ajouter un dossier', () => choisir({ webkitdirectory: true }, pickedFolder)),
                btn('Ajouter des fichiers', () => choisir({ multiple: true }, simples)),
                btn('Ajouter le contenu d\'un .zip', () => choisir({ accept: '.zip' }, archives)),
            ),
        el('p', {
            className: 'attention',
            textContent:
                "Ces fichiers arriveront sur les PC de vos membres. N'envoyez que des programmes dont vous êtes sûr, et retirez vos mots de passe et comptes des réglages.",
        }),
    );

    if (founder())
    {
        acceptDrops(panneau, deposer);
    }

    return panneau;
}

function deposerFichier(adresse, fichier, surAvancement, surDebut)
{
    return new Promise((reussir, echouer) =>
    {
        const requete = new XMLHttpRequest();

        surDebut(requete);
        requete.open('PUT', adresse);
        requete.setRequestHeader('X-Raxo', '1');
        requete.upload.onprogress = (evenement) => surAvancement(evenement.loaded);

        requete.onload = () =>
        {
            let message = `${fichier.name} n'a pas pu être ajouté.`;

            if (requete.status < 300)
            {
                reussir();
                return;
            }

            try
            {
                message = JSON.parse(requete.responseText).error || message;
            }
            catch
            {
                /* réponse sans message */
            }

            echouer(new Error(message));
        };

        requete.onerror = () => echouer(new Error('La connexion au serveur a été coupée.'));
        requete.onabort = () => echouer(new Error('Ajout interrompu.'));
        requete.send(fichier);
    });
}

/** liste : { file, dir, ouvrir }. Un fichier après l'autre ; ceux déjà arrivés restent en cas d'arrêt. */
async function deposerFichiers(envoi, liste, avancement)
{
    const total = liste.reduce((somme, element) => somme + element.file.size, 0);
    const texte = el('strong');
    const barre = el('progress', { max: total || 1, value: 0, ariaLabel: 'Ajout des fichiers' });
    let requete = null;
    let arrete = false;
    let termines = 0;

    const interrompre = btn('Interrompre', () =>
    {
        arrete = true;
        requete?.abort();
    });

    avancement.replaceChildren(texte, barre, el('div', {}, interrompre));
    avancement.hidden = false;

    try
    {
        for (const [position, element] of liste.entries())
        {
            let chemin = element.file.name;

            if (arrete)
            {
                throw new Error('Ajout interrompu.');
            }

            if (element.dir)
            {
                chemin = `${element.dir}/${chemin}`;
            }

            texte.textContent = `Ajout de ${element.file.name} (${position + 1} sur ${liste.length})`;

            await deposerFichier(
                `/api${cheminEnvoi(envoi.id)}/file?path=${encodeURIComponent(chemin)}&extract=${!!element.ouvrir}`,
                element.file,
                (recus) => (barre.value = termines + recus),
                (nouvelle) => (requete = nouvelle),
            );

            termines += element.file.size;
            barre.value = termines;
        }

        toast(plural(liste.length, 'fichier ajouté.', 'fichiers ajoutés.'));
    }
    catch (echec)
    {
        toast(echec.message);
    }

    if (avancement.isConnected)
    {
        await route(true);
    }
}

// ---------- suivi ----------
function ligneSuivi(suivi)
{
    const [texte, couleur] = ETATS_ENVOI[suivi.state] || [suivi.state, 'muted'];
    const etat = el('span', { className: couleur, textContent: texte });
    let presence = 'jamais vu';

    if (suivi.online)
    {
        presence = 'en ligne';
    }
    else if (suivi.lastSeen)
    {
        presence = 'vu ' + when(suivi.lastSeen);
    }

    return el(
        'div',
        { className: 'ligne' },
        el(
            'div',
            {},
            el('strong', { textContent: suivi.device }),
            el('small', { textContent: `${suivi.user}, ${presence}` }),
            suivi.error && el('small', { className: 'bad', textContent: suivi.error }),
        ),
        el('div', {}, etat, suivi.date && el('small', { textContent: when(suivi.date) })),
    );
}

function dessinerSuivi(section, envoi)
{
    let liste = el('p', {
        className: 'empty',
        textContent: "Aucun PC pour l'instant : les personnes visées ne se sont pas encore connectées avec le launcher.",
    });

    if (envoi.devices.length)
    {
        liste = el('div', { className: 'lignes' }, envoi.devices.map(ligneSuivi));
    }

    section.replaceChildren(
        el('h2', { textContent: 'Où en sont les PC' }),
        el('p', { className: 'muted', textContent: `${resumerSuivi(envoi)}. Envoyé ${when(envoi.sent)}.` }),
        el('br'),
        liste,
    );
}

/** Seul le suivi est redessiné : ce qui est saisi au-dessus n'est pas perdu. */
function suivreEnvoi(section, envoi)
{
    setTimeout(async () =>
    {
        if (!section.isConnected)
        {
            return;
        }

        if (!document.hidden)
        {
            try
            {
                const espace = await api('/admin/deployments');
                const actuel = espace.deployments.find((autre) => autre.id === envoi.id);

                if (actuel)
                {
                    dessinerSuivi(section, actuel);
                }
            }
            catch
            {
                /* nouvel essai au prochain passage */
            }
        }

        suivreEnvoi(section, envoi);
    }, DELAI_SUIVI_ENVOI);
}
