'use strict';

/* Backoffice, page Émulateurs : télécharger ceux de la liste, ajouter d'autres sources, et installer DOSBox et MAME. */
const ICONE_EMULATEURS =
    'M7.4 8.4h9.2a4.4 4.4 0 0 1 4.3 5.3l-.6 2.7a2.2 2.2 0 0 1-3.8.9l-1.7-2H9.2l-1.7 2a2.2 2.2 0 0 1-3.8-.9l-.6-2.7a4.4 4.4 0 0 1 4.3-5.3zM8 10.6v3M6.5 12.1h3M15.6 12.1h.1';

const TYPES_SOURCE = [
    ['github', 'Projet GitHub', 'https://github.com/auteur/projet'],
    ['gitlab', 'Projet GitLab', 'https://gitlab.com/auteur/projet'],
    ['forgejo', 'Projet Codeberg, Forgejo ou Gitea', 'https://codeberg.org/auteur/projet'],
    ['direct', 'Lien direct vers un fichier .zip ou .7z', 'https://exemple.org/emulateur-win64.zip'],
];

const DELAI_SUIVI = 1500;

// Gardés quand la page est redessinée.
let texteEmulateurs = '';
let consoleEmulateurs = '';

const surPageEmulateurs = () => location.hash.split('/')[1] === 'emulateurs';

// ---------- textes ----------
function nommerVersion(version)
{
    const jour = /^(\d{4})-(\d{2})-(\d{2})$/.exec(version);

    if (jour)
    {
        return `Version du ${jour[3]}/${jour[2]}/${jour[1]}`;
    }

    if (version)
    {
        return `Version ${version}`;
    }

    return 'Téléchargé';
}

function aUneMiseAJour(emulateur)
{
    return !!emulateur.installed && !!emulateur.latest && emulateur.latest !== emulateur.installed.version;
}

function pastilleEtat(emulateur)
{
    if (aUneMiseAJour(emulateur))
    {
        return el('span', { className: 'attention', textContent: 'Mise à jour disponible' });
    }

    if (emulateur.installed)
    {
        return el('span', { className: 'on', textContent: nommerVersion(emulateur.installed.version) });
    }

    return el('span', { className: 'muted', textContent: 'Non téléchargé' });
}

/** Avancement ; la barre reste indéterminée quand la source ne donne pas la taille du fichier. */
function barreAvancement(etape, pourcentage)
{
    const barre = el('progress', { max: 100, ariaLabel: etape });

    if (pourcentage > 0)
    {
        barre.value = pourcentage;
    }

    return el('div', { className: 'envoi' }, el('strong', { textContent: etape + '…' }), barre);
}

function texteControle(installe)
{
    let controle = "la source ne publie pas d'empreinte à comparer";

    if (installe.verified)
    {
        controle = 'empreinte conforme à celle publiée par la source';
    }

    return `Dossier « ${installe.folder} », ${size(installe.size)} ; ${controle}.`;
}

// ---------- carte d'un émulateur ----------
function carteEmulateur(emulateur, espace, actualiser)
{
    const source = emulateur.source;
    const consoles = source.platforms.join(', ');
    const adresse = source.address.replace('https://', '');
    const carte = el('section', { className: 'service' });

    carte.append(
        el('header', {}, el('h2', { textContent: source.name }), pastilleEtat(emulateur)),
        el('div', { className: 'consoles' }, source.platforms.map((nom) => el('span', { textContent: nom }))),
    );

    if (source.description)
    {
        carte.append(el('p', { textContent: source.description }));
    }

    carte.append(el('p', { className: 'provenance' }, 'Source : ', outside(source.address, adresse)));

    if (emulateur.running)
    {
        carte.append(barreAvancement(emulateur.step, emulateur.percent));
    }

    if (emulateur.error)
    {
        carte.append(el('p', { className: 'error', textContent: emulateur.error }));
    }

    if (emulateur.installed)
    {
        carte.append(el('p', { textContent: texteControle(emulateur.installed) }));

        if (consoles && source.arguments === null)
        {
            carte.append(
                el('p', { textContent: "Aucun jeu ne s'ouvre directement avec : il se lance à part." }),
            );
        }
    }

    if (emulateur.existing)
    {
        carte.append(
            el('p', {
                textContent: `Votre bibliothèque a déjà le sien (${emulateur.existing}). Il reste en place et continue de servir à vos jeux.`,
            }),
        );
    }

    carte.append(el('div', { className: 'actions' }, boutonsEmulateur(emulateur, espace, actualiser)));

    return carte;
}

function boutonsEmulateur(emulateur, espace, actualiser)
{
    const source = emulateur.source;
    const chemin = '/admin/emulators/' + source.id;
    const boutons = [];

    /** Action, puis nouvel état de la page. */
    const agir = (message, executer, question) =>
        guard(async () =>
        {
            if (question && !(await ask(question)))
            {
                return;
            }

            try
            {
                await executer();
                toast(message);
            }
            finally
            {
                await actualiser();
            }
        });

    if (emulateur.running)
    {
        if (founder())
        {
            boutons.push(btn('Interrompre', agir('Interruption demandée.', () => api(chemin + '/cancel', 'POST'))));
        }

        return boutons;
    }

    if (founder())
    {
        boutons.push(boutonTelecharger(emulateur, espace, agir));
    }

    if (emulateur.installed && source.kind !== 'direct' && !aUneMiseAJour(emulateur))
    {
        boutons.push(btn('Chercher une nouvelle version', guard(() => chercherVersion(emulateur, actualiser))));
    }

    if (emulateur.installed && founder())
    {
        boutons.push(
            btn(
                'Retirer',
                agir(
                    `${source.name} est retiré.`,
                    () => api(chemin, 'DELETE'),
                    `Retirer ${source.name} du serveur ? Seuls ses propres fichiers sont effacés : les roms, BIOS et sauvegardes rangés dans son dossier restent en place.`,
                ),
            ),
        );
    }

    if (source.custom && founder())
    {
        boutons.push(btn('Modifier la source', () => formulaireSource(source, espace, actualiser)));
    }

    if (source.custom && founder() && !emulateur.installed)
    {
        boutons.push(
            btn(
                'Supprimer la source',
                agir(
                    'Source supprimée.',
                    () => api('/admin/emulators/sources/' + source.id, 'DELETE'),
                    `Supprimer ${source.name} de la liste ?`,
                ),
            ),
        );
    }

    return boutons;
}

function boutonTelecharger(emulateur, espace, agir)
{
    const telecharger = agir('Téléchargement lancé.', () =>
        api(`/admin/emulators/${emulateur.source.id}/install`, 'POST'),
    );

    let texte = 'Télécharger';
    let principal = true;
    let bouton;

    if (aUneMiseAJour(emulateur))
    {
        texte = `Mettre à jour : ${nommerVersion(emulateur.latest).toLowerCase()}`;
    }
    else if (emulateur.installed)
    {
        texte = 'Télécharger de nouveau';
        principal = false;
    }

    bouton = btn(texte, telecharger, principal);
    bouton.disabled = !!espace.problem;

    return bouton;
}

async function chercherVersion(emulateur, actualiser)
{
    let espace;
    let trouve;

    await api(`/admin/emulators/${emulateur.source.id}/check`, 'POST');
    espace = await actualiser();
    trouve = espace.emulators.find((autre) => autre.source.id === emulateur.source.id);

    if (aUneMiseAJour(trouve))
    {
        toast(`${nommerVersion(trouve.latest)} disponible.`);
    }
    else
    {
        toast('Vous avez la dernière version.');
    }
}

/** Interroge une source après l'autre ; une source en panne n'arrête pas les suivantes. */
async function chercherToutesLesVersions(espace, bouton, actualiser)
{
    const aVerifier = espace.emulators.filter(
        (emulateur) => emulateur.installed && !emulateur.running && emulateur.source.kind !== 'direct',
    );

    const echecs = [];
    let nouvelEspace;
    let nombre;
    let message;

    bouton.disabled = true;

    for (const emulateur of aVerifier)
    {
        bouton.textContent = `Recherche : ${emulateur.source.name}…`;

        try
        {
            await api(`/admin/emulators/${emulateur.source.id}/check`, 'POST');
        }
        catch
        {
            echecs.push(emulateur.source.name);
        }
    }

    nouvelEspace = await actualiser();
    nombre = nouvelEspace.emulators.filter(aUneMiseAJour).length;
    message = 'Tous vos émulateurs sont à jour.';

    if (nombre > 0)
    {
        message = plural(nombre, 'mise à jour disponible.', 'mises à jour disponibles.');
    }
    else if (echecs.length)
    {
        message = '';
    }

    if (echecs.length)
    {
        message += ` Sans réponse : ${echecs.join(', ')}.`;
    }

    toast(message.trim());
}

// ---------- ajouter une source ----------
function listerConsoles(espace)
{
    const noms = new Set(espace.emulators.flatMap((emulateur) => emulateur.source.platforms));

    noms.delete('Plusieurs consoles');

    return [...noms].sort((premier, second) => premier.localeCompare(second));
}

function formulaireSource(source, espace, actualiser)
{
    const dialogue = $('question');
    const choisies = new Set(source?.platforms || []);
    const erreur = el('p', { className: 'error' });
    const nom = el('input', { value: source?.name || '', maxLength: 60, required: true });

    const type = el(
        'select',
        {},
        TYPES_SOURCE.map(([value, textContent]) => el('option', { value, textContent })),
    );

    const adresse = el('input', { type: 'url', value: source?.address || '', maxLength: 500, required: true });
    const autre = el('input', { maxLength: 60, placeholder: 'Son nom exact dans LaunchBox' });

    const options = el('input', {
        value: source?.arguments || '',
        maxLength: 200,
        placeholder: 'Par exemple --fullscreen',
    });

    const filtre = el('input', {
        value: source?.filter || '',
        maxLength: 120,
        placeholder: 'Par exemple emulateur-*-win64.zip',
    });

    const programme = el('input', {
        value: source?.program || '',
        maxLength: 120,
        placeholder: 'Par exemple emulateur.exe',
    });

    const enregistrer = el('button', { className: 'btn main', textContent: 'Ajouter' });
    const champFiltre = field('Nom du paquet, où * remplace une partie', filtre);
    let titre = 'Ajouter une source';

    const adapter = () =>
    {
        adresse.placeholder = TYPES_SOURCE.find(([id]) => id === type.value)[2];
        champFiltre.hidden = type.value === 'direct';
    };

    const cocher = (console, choisie) =>
    {
        if (choisie)
        {
            choisies.add(console);
        }
        else
        {
            choisies.delete(console);
        }
    };

    const envoyer = async () =>
    {
        const consoles = [...choisies];
        let chemin = '/admin/emulators/sources';
        let methode = 'POST';

        if (autre.value.trim())
        {
            consoles.push(autre.value.trim());
        }

        if (source)
        {
            chemin += '/' + source.id;
            methode = 'PUT';
        }

        await api(chemin, methode, {
            name: nom.value,
            kind: type.value,
            address: adresse.value,
            platforms: consoles,
            filter: filtre.value,
            program: programme.value,
            arguments: options.value,
        });
    };

    const formulaire = el(
        'form',
        {},
        field("Nom de l'émulateur", nom),
        field('Type de source', type),
        field('Adresse', adresse),
        el(
            'details',
            { open: choisies.size > 0 },
            el('summary', { textContent: 'Consoles émulées' }),
            el('p', {
                className: 'muted',
                textContent:
                    "Les jeux de ces consoles s'ouvrent avec cet émulateur, si LaunchBox ne leur en donne pas déjà un.",
            }),
            el(
                'div',
                { className: 'choix-consoles' },
                listerConsoles(espace).map((console) =>
                    check(console, choisies.has(console), (evenement) => cocher(console, evenement.target.checked)),
                ),
            ),
            field('Autre console', autre),
            field('Options de lancement, placées avant le fichier du jeu', options),
        ),
        el(
            'details',
            { open: !!(source?.filter || source?.program) },
            el('summary', { textContent: 'Choix du fichier' }),
            el('p', {
                className: 'muted',
                textContent:
                    'Laissez vide : le serveur prend le paquet Windows 64 bits et son programme principal. À préciser seulement si ce choix est mauvais.',
            }),
            champFiltre,
            field('Nom du programme', programme),
        ),
        el('p', {
            className: 'attention',
            textContent:
                "Ces programmes seront lancés sur les PC des joueurs. N'ajoutez qu'une source en laquelle vous avez confiance.",
        }),
        erreur,
        el('div', { className: 'actions' }, enregistrer, btn('Annuler', () => dialogue.close())),
    );

    if (source)
    {
        titre = `Modifier ${source.name}`;
        type.value = source.kind;
        enregistrer.textContent = 'Enregistrer';
    }

    type.onchange = adapter;
    adapter();

    formulaire.onsubmit = async (evenement) =>
    {
        evenement.preventDefault();
        erreur.textContent = '';
        enregistrer.disabled = true;

        try
        {
            await envoyer();
            dialogue.close();
            toast('Source enregistrée.');
            await actualiser();
        }
        catch (echec)
        {
            erreur.textContent = echec.message;
        }

        enregistrer.disabled = false;
    };

    dialogue.className = 'ask large';
    dialogue.setAttribute('aria-label', titre);
    dialogue.onclose = null;
    dialogue.onclick = null;
    dialogue.replaceChildren(el('h2', { textContent: titre }), formulaire);
    dialogue.showModal();
}

// ---------- DOSBox et MAME ----------
/** Installés à part : le launcher les lance sur les dossiers partagés de jeux DOS et d'arcade. */
function carteOutil(outil, partages)
{
    const installe = outil.installed;
    const utilisateurs = partages.filter((partage) => partage.player === outil.id);
    const ancien = installe && outil.latest && outil.latest !== installe.version;
    const carte = el('section', { className: 'service' });
    const boutons = [];
    let etat = el('span', { className: 'muted', textContent: 'Non installé' });
    let usage = `Aucun dossier ne l'utilise. Dans un dossier partagé de jeux, choisissez ${outil.name} comme émulateur.`;
    let texteInstaller = 'Installer';

    if (installe)
    {
        etat = el('span', { className: 'on', textContent: `Version ${installe.version}` });
    }

    carte.append(
        el('header', {}, el('h2', { textContent: outil.name }), etat),
        el('p', { textContent: outil.description }),
        el(
            'p',
            { className: 'provenance' },
            'Source : ',
            outside(outil.source, outil.source.replace('https://', '')),
            ', le dépôt officiel. Le fichier est refusé si son empreinte ne correspond pas à celle publiée.',
        ),
    );

    if (outil.running)
    {
        carte.append(barreAvancement(outil.step, outil.percent));
    }

    if (outil.error)
    {
        carte.append(el('p', { className: 'error', textContent: outil.error }));
    }

    if (installe && !outil.running)
    {
        if (utilisateurs.length)
        {
            usage = `Utilisé par : ${utilisateurs.map((partage) => partage.name).join(', ')}.`;
        }

        carte.append(el('p', { textContent: usage }));
    }

    if (outil.running && founder())
    {
        boutons.push(
            btn(
                'Interrompre',
                act('Interruption demandée.', () => api(`/admin/tools/${outil.id}/cancel`, 'POST')),
            ),
        );
    }

    if (!outil.running && founder() && (!installe || ancien))
    {
        if (installe)
        {
            texteInstaller = `Passer à la version ${outil.latest}`;
        }

        boutons.push(
            btn(
                texteInstaller,
                act('Installation lancée.', () => api(`/admin/tools/${outil.id}/install`, 'POST')),
                true,
            ),
        );
    }

    if (!outil.running && installe && !ancien)
    {
        boutons.push(btn('Chercher une nouvelle version', guard(() => chercherVersionOutil(outil))));
    }

    if (!outil.running && installe && founder())
    {
        boutons.push(
            btn(
                'Retirer',
                act(
                    `${outil.name} est retiré.`,
                    () => api('/admin/tools/' + outil.id, 'DELETE'),
                    `Retirer ${outil.name} du serveur ? Les jeux des dossiers partagés restent en place, mais ne pourront plus être copiés pour jouer.`,
                ),
            ),
        );
    }

    carte.append(el('div', { className: 'actions' }, boutons));

    return carte;
}

async function chercherVersionOutil(outil)
{
    const outils = await api(`/admin/tools/${outil.id}/check`, 'POST');
    const trouve = outils.find((autre) => autre.id === outil.id);

    if (trouve.latest === trouve.installed.version)
    {
        toast('Vous avez la dernière version.');
    }
    else
    {
        toast(`La version ${trouve.latest} est disponible.`);
    }

    await route(true);
}

// ---------- page ----------
function filtrerEmulateurs(emulateurs)
{
    const texte = texteEmulateurs.trim().toLowerCase();

    return emulateurs.filter((emulateur) =>
    {
        const source = emulateur.source;
        const contenu = [source.name, source.description, ...source.platforms].join(' ').toLowerCase();

        return contenu.includes(texte) && (!consoleEmulateurs || source.platforms.includes(consoleEmulateurs));
    });
}

function sectionEmulateurs(titre, emulateurs, espace, actualiser)
{
    if (!emulateurs.length)
    {
        return '';
    }

    return el(
        'section',
        {},
        el('h2', { textContent: titre }),
        el(
            'div',
            { className: 'deux' },
            emulateurs.map((emulateur) => carteEmulateur(emulateur, espace, actualiser)),
        ),
    );
}

async function emulateursPage()
{
    const [premierEspace, outils, partages] = await Promise.all([
        api('/admin/emulators'),
        api('/admin/tools'),
        api('/admin/shares'),
    ]);

    let espace = premierEspace;
    let suivi;

    const liste = el('div', { className: 'form' });
    const consoles = el('select', { ariaLabel: 'Console' });

    const recherche = el('input', {
        type: 'search',
        placeholder: 'Rechercher un émulateur ou une console',
        ariaLabel: 'Rechercher un émulateur ou une console',
        value: texteEmulateurs,
    });

    const verifier = btn('Chercher les mises à jour', null);

    const remplirConsoles = () =>
    {
        const noms = listerConsoles(espace);

        if (!noms.includes(consoleEmulateurs))
        {
            consoleEmulateurs = '';
        }

        consoles.replaceChildren(
            el('option', { value: '', textContent: 'Toutes les consoles' }),
            ...noms.map((nom) => el('option', { value: nom, textContent: nom })),
        );

        consoles.value = consoleEmulateurs;
    };

    const dessiner = () =>
    {
        const trouves = filtrerEmulateurs(espace.emulators);
        const presents = trouves.filter((emulateur) => emulateur.installed);
        const disponibles = trouves.filter((emulateur) => !emulateur.installed);
        const sections = [
            sectionEmulateurs('Sur le serveur', presents, espace, actualiser),
            sectionEmulateurs('À télécharger', disponibles, espace, actualiser),
        ].filter(Boolean);

        if (!sections.length)
        {
            sections.push(el('p', { className: 'empty', textContent: 'Aucun émulateur ne correspond.' }));
        }

        verifier.textContent = 'Chercher les mises à jour';
        verifier.disabled = false;
        verifier.hidden = !espace.emulators.some((emulateur) => emulateur.installed);
        liste.replaceChildren(...sections);
    };

    /** Tant qu'un téléchargement avance, seule la liste est redessinée : la recherche en cours n'est pas perdue. */
    const suivre = () =>
    {
        clearTimeout(suivi);

        if (espace.emulators.some((emulateur) => emulateur.running))
        {
            suivi = setTimeout(async () =>
            {
                if (surPageEmulateurs() && liste.isConnected)
                {
                    await actualiser().catch(suivre);
                }
            }, DELAI_SUIVI);
        }
    };

    async function actualiser()
    {
        espace = await api('/admin/emulators');
        remplirConsoles();
        dessiner();
        suivre();

        return espace;
    }

    recherche.oninput = () =>
    {
        texteEmulateurs = recherche.value;
        dessiner();
    };

    consoles.onchange = () =>
    {
        consoleEmulateurs = consoles.value;
        dessiner();
    };

    verifier.onclick = guard(() => chercherToutesLesVersions(espace, verifier, actualiser));

    if (outils.some((outil) => outil.running))
    {
        setTimeout(() =>
        {
            if (surPageEmulateurs() && !$('question').open && document.activeElement !== recherche)
            {
                route(true);
            }
        }, 2000);
    }

    remplirConsoles();
    dessiner();
    suivre();

    return [
        el('h1', { textContent: 'Émulateurs' }),
        el('p', {
            className: 'muted provenance',
            textContent: `Chaque émulateur vient du site de son projet, en version Windows 64 bits, et se range dans ${espace.folder}. Les jeux des consoles sans émulateur s'en servent aussitôt ; ceux déjà réglés dans LaunchBox ne changent pas. Aucun jeu ni BIOS n'est fourni.`,
        }),
        locked(),
        espace.problem && el('p', { className: 'bad', textContent: espace.problem }),
        el(
            'div',
            { className: 'outils' },
            recherche,
            consoles,
            verifier,
            founder() && btn('Ajouter une source', () => formulaireSource(null, espace, actualiser), true),
        ),
        liste,
        el(
            'section',
            {},
            el('h2', { textContent: 'Jeux DOS et arcade des dossiers partagés' }),
            el('p', {
                className: 'muted',
                textContent:
                    'Ces deux émulateurs sont réglés par RaxoShare : le launcher les copie et les lance tout seul sur les dossiers qui les utilisent.',
            }),
        ),
        el(
            'div',
            { className: 'deux' },
            outils.map((outil) => carteOutil(outil, partages)),
        ),
    ];
}
