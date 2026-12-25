'use strict';

/* Backoffice : réservé aux administrateurs. L'affichage suit les droits, mais c'est le serveur qui les vérifie. */
let info;
let me;
let state;
let timer;
let current = '';

function icon(d)
{
    const ns = 'http://www.w3.org/2000/svg';
    const s = document.createElementNS(ns, 'svg');
    const p = document.createElementNS(ns, 'path');

    s.setAttribute('viewBox', '0 0 24 24');
    s.setAttribute('aria-hidden', 'true');
    s.setAttribute('class', 'ico');
    p.setAttribute('d', d);
    s.append(p);
    return s;
}

const FOLDER =
    'M3.4 7.4A1.8 1.8 0 0 1 5.2 5.6h4.2l2 2.4h7.4a1.8 1.8 0 0 1 1.8 1.8v7.4a1.8 1.8 0 0 1-1.8 1.8H5.2a1.8 1.8 0 0 1-1.8-1.8z';

const ALERT = 'M12 3.6 21.4 19.6H2.6zM12 9.6v4.6M12 16.9v.1';

// ---------- connexion ----------
function signedOut(message)
{
    clearTimeout(timer);
    $('shell').hidden = true;
    $('auth').hidden = false;

    const setup = info.needsSetup;
    const input = (type, autocomplete) => el('input', { type, autocomplete, required: true });

    const code = input('text', 'off');
    const user = input('text', 'username');
    const password = input('password', setup ? 'new-password' : 'current-password');

    const error = el('div', { className: 'error', textContent: message || '' });

    const go = el('button', {
        className: 'btn main',
        textContent: setup ? 'Créer le compte administrateur' : 'Se connecter',
    });

    error.setAttribute('role', 'alert');

    const form = el(
        'form',
        {},
        setup && field("Code d'installation", code),
        field('Identifiant', user),
        field(setup ? 'Mot de passe (10 caractères au moins)' : 'Mot de passe', password),
        go,
        error,
    );

    form.onsubmit = async (ev) =>
    {
        ev.preventDefault();
        error.textContent = '';
        go.disabled = true;
        const login = { user: user.value, password: password.value };

        try
        {
            if (info.needsSetup)
            {
                await api('/setup', 'POST', { code: code.value, ...login });
                info.needsSetup = false;
            }

            await api('/login', 'POST', login);
            await start();
        }
        catch (e)
        {
            error.textContent = e.message;
            go.disabled = false;
        }
    };

    $('auth').replaceChildren(
        el(
            'div',
            { className: 'auth-card' },
            el('a', { className: 'logo', href: '/' }, 'Raxo', el('b', { textContent: 'Share' })),
            el('h1', { textContent: 'Backoffice' }),
            el('p', {
                textContent: setup
                    ? "Ce serveur n'a pas encore d'administrateur. Le code d'installation s'affiche sur le PC serveur (menu Démarrer, « Serveur RaxoShare »), ou dans les journaux du conteneur avec Docker."
                    : 'Réservé aux administrateurs. Pour jouer, utilisez le launcher.',
            }),
            form,
        ),
    );

    form.querySelector('input').focus();
}

const logout = guard(async () =>
{
    await api('/logout', 'POST');
    signedOut();
});

// ---------- tableau de bord ----------
const founder = () => me.role === 'founder';

const locked = () =>
    !founder() &&
    el('p', { className: 'muted', textContent: 'Seul un fondateur peut modifier ces réglages.' });

const facts = (rows) =>
    el(
        'dl',
        {},
        rows
            .filter(Boolean)
            .map(([name, value]) => el('div', {}, el('dt', { textContent: name }), el('dd', {}, value))),
    );

const stat = (value, label) => el('div', {}, el('strong', { textContent: value }), label);

/** Chaque programme a son propre numéro. Launcher et app : ceux que ce serveur propose en téléchargement. */
function versionsPanel()
{
    let launcher = 'Non publié sur ce serveur';
    let android = 'Non publiée sur ce serveur';

    if (info.hasInstaller)
    {
        launcher = info.launcherVersion;
    }

    if (info.hasAndroid)
    {
        android = info.androidVersion;
    }

    return el(
        'section',
        { className: 'panel' },
        el('h2', { textContent: 'Versions' }),
        facts([
            ['Backoffice', info.version],
            ['Launcher Windows', launcher],
            ['App Android', android],
        ]),
    );
}

async function statusPage()
{
    const s = state;
    const b = s.backup;
    const late = b.next && new Date(b.next) < new Date();

    const notes = [
        s.libraryProblem && ['#/dossiers', s.libraryProblem],
        s.reports > 0 && ['#/reports', plural(s.reports, 'signalement à traiter', 'signalements à traiter')],
        s.domainError && ['#/domain', 'Nom de domaine : ' + s.domainError],
        b.error && ['#/backups', 'Dernière sauvegarde : ' + b.error],
        !b.next && ['#/backups', 'La sauvegarde automatique est désactivée.'],
        s.updateAvailable && !bandeauVisible() && ['#/server', `RaxoShare ${s.updateAvailable} est disponible.`],
        s.updateError && ['#/server', 'Mise à jour : ' + s.updateError],
        s.restartNeeded && ['#/server', 'Un réglage réseau attend le redémarrage du serveur.'],
        ...s.disks
            .filter((d) => d.free < 10 * 1024 ** 3)
            .map((d) => ['#/dossiers', `Il reste ${size(d.free)} sur ${d.name}`]),
    ].filter(Boolean);

    const up = (Date.now() - new Date(s.started)) / 1000;
    let prochaineSauvegarde;

    if (!b.next)
    {
        prochaineSauvegarde = 'Désactivée';
    }
    else if (late)
    {
        prochaineSauvegarde = 'Imminente';
    }
    else
    {
        prochaineSauvegarde =
            dayName(b.next) +
            ' à ' +
            new Date(b.next).toLocaleTimeString('fr-FR', {
                hour: '2-digit',
                minute: '2-digit',
            });
    }

    return [
        el('h1', { textContent: 'Tableau de bord' }),
        el(
            'div',
            { className: 'etat' + (s.libraryProblem ? ' alerte' : '') },
            el('span', { className: 'voyant' }),
            el(
                'div',
                {},
                el('h2', {
                    textContent: s.libraryProblem
                        ? 'Le serveur tourne, mais sans bibliothèque'
                        : 'Le serveur fonctionne',
                }),
                el('p', {
                    textContent: `${s.host}, démarré depuis ${up < 86400 ? time(up) : plural(Math.floor(up / 86400), 'jour', 'jours')}`,
                }),
            ),
            el(
                'div',
                { className: 'actions' },
                b.running
                    ? el('strong', { textContent: 'Sauvegarde en cours…' })
                    : btn(
                        'Sauvegarder maintenant',
                        act('Sauvegarde lancée.', () => api('/admin/backups', 'POST')),
                    ),
            ),
        ),
        notes.length > 0 &&
            el(
                'div',
                { className: 'avis' },
                notes.map(([href, text]) => el('a', { href }, icon(ALERT), text)),
            ),
        el(
            'div',
            { className: 'stats' },
            stat(s.games, s.games < 2 ? 'jeu partagé' : 'jeux partagés'),
            stat(size(s.librarySize), 'de bibliothèque'),
            stat(s.users, s.users < 2 ? 'compte' : 'comptes'),
            stat(s.online, 'en ligne'),
        ),
        el(
            'div',
            { className: 'deux' },
            el(
                'section',
                { className: 'panel' },
                el('h2', { textContent: 'Disques' }),
                s.disks.map((d) =>
                    el(
                        'div',
                        { className: 'disque' },
                        el(
                            'div',
                            {},
                            el('span', { textContent: d.name }),
                            el('small', { textContent: `${size(d.free)} libres sur ${size(d.total)}` }),
                        ),
                        el('progress', {
                            max: d.total,
                            value: d.total - d.free,
                            ariaLabel: `Espace utilisé sur ${d.name}`,
                        }),
                    ),
                ),
            ),
            el(
                'section',
                { className: 'panel' },
                el('h2', { textContent: 'Serveur' }),
                facts([
                    ['Fonctionnement', s.host],
                    ['Port', String(s.port)],
                    ['Émulateurs', String(s.emulators)],
                    ['Dernière sauvegarde', b.last ? when(b.last) : 'Aucune'],
                    ['Prochaine sauvegarde', prochaineSauvegarde],
                ]),
            ),
            versionsPanel(),
        ),
    ];
}

// ---------- dossiers du serveur ----------
const PLACES = {
    launchbox: [
        'Fiches LaunchBox',
        'Facultatif : si vous utilisez LaunchBox, ses titres, ses images et ses réglages sont repris.',
        'M4 5.4h16v13.2H4zM4 9.4h16M8 13h4M8 15.8h7',
    ],
    emulators: [
        'Émulateurs',
        'Les émulateurs, avec leurs jeux dans « Roms ».',
        ICONE_EMULATEURS,
    ],
    games: [
        'Jeux',
        'Vos jeux, et tous les fichiers rangés avec eux.',
        'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM12 14.2a2.2 2.2 0 1 0 0-4.4 2.2 2.2 0 0 0 0 4.4z',
    ],
    images: [
        'Images des jeux',
        "Jaquettes, fonds, logos et captures d'écran des fiches.",
        'M4 5.4h16v13.2H4zM4 16l4.6-4.6 3.6 3.6 2.4-2.4L20 18M15.4 9.4h.1',
    ],
    videos: [
        'Vidéos',
        'Bandes-annonces proposées sur la fiche des jeux.',
        'M4 6h11v12H4zM15 10.4l5.4-3v9.2l-5.4-3',
    ],
    manuals: [
        'Notices',
        "Les modes d'emploi en PDF, proposés sur la fiche des jeux.",
        'M12 6.4C10 5 7 4.8 4 5.4v13c3-.6 6-.4 8 1 2-1.4 5-1.6 8-1v-13c-3-.6-6-.4-8 1zM12 6.4v13',
    ],
    captures: [
        "Captures d'écran des joueurs",
        'Les captures publiées sur les profils. Celles déjà publiées sont déplacées avec le dossier.',
        'M4.6 7.4h2.8l1.7-2.6h5.8l1.7 2.6h2.8A1.6 1.6 0 0 1 21 9v9a1.6 1.6 0 0 1-1.6 1.6H4.6A1.6 1.6 0 0 1 3 18V9a1.6 1.6 0 0 1 1.6-1.6zM12 16.6a3.4 3.4 0 1 0 0-6.8 3.4 3.4 0 0 0 0 6.8z',
    ],
    photos: [
        'Photos de profil',
        'Photos et bannières des membres, déplacées elles aussi avec le dossier.',
        'M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4.4 20.4a7.6 7.6 0 0 1 15.2 0',
    ],
    storage: [
        'Espace de stockage',
        'Où créer les dossiers neufs. Ceux qui existent déjà ne changent pas de place.',
        'M4 5h16v5.6H4zM4 13.4h16V19H4zM7.4 7.8h.1M7.4 16.2h.1M11 7.8h6M11 16.2h6',
    ],
    backups: [
        'Sauvegardes',
        "De préférence sur un autre disque que le serveur. Les sauvegardes déjà faites restent dans l'ancien dossier.",
        'M12 3.4v10M8 9.6l4 4 4-4M4 15.4v3.4A1.6 1.6 0 0 0 5.6 20.4h12.8a1.6 1.6 0 0 0 1.6-1.6v-3.4',
    ],
};

/** Choix d'un dossier du PC serveur, que le navigateur ne peut pas parcourir lui-même. */
function pickFolder(title, from)
{
    return new Promise((done) =>
    {
        const d = $('question');
        const path = el('input', { value: from, ariaLabel: 'Chemin du dossier' });
        const list = el('ul');
        const error = el('p', { className: 'error' });

        const open = async (to) =>
        {
            try
            {
                const f = await api('/admin/folders?path=' + encodeURIComponent(to));
                path.value = f.path;
                error.textContent = '';

                const row = (name, target, d = FOLDER) =>
                    el(
                        'li',
                        {},
                        el('button', { type: 'button', onclick: () => open(target) }, icon(d), name),
                    );

                list.replaceChildren(
                    ...(f.parent != null ? [row('Dossier parent', f.parent, 'M12 19V5M6 11l6-6 6 6')] : []),
                    ...f.folders.map((x) => row(x.name, x.path)),
                );

                if (!f.folders.length)
                {
                    list.append(el('li', { className: 'muted', textContent: 'Aucun sous-dossier.' }));
                }
            }
            catch (e)
            {
                error.textContent = e.message;

                if (!list.firstChild)
                {
                    await open('');
                }
            }
        };

        d.className = 'ask dossiers';
        d.returnValue = '';
        d.setAttribute('aria-label', title);

        d.replaceChildren(
            el('h2', { textContent: title }),
            el(
                'form',
                {
                    className: 'chemin',
                    onsubmit: (e) =>
                    {
                        e.preventDefault();
                        open(path.value);
                    },
                },
                path,
                el('button', { className: 'btn', textContent: 'Ouvrir' }),
            ),
            error,
            list,
            el(
                'div',
                { className: 'actions' },
                btn('Choisir ce dossier', () => d.close('oui'), true),
                btn('Annuler', () => d.close()),
            ),
        );

        d.onclick = null;

        d.onclose = () =>
        {
            d.className = 'ask';
            done(d.returnValue === 'oui' ? path.value : null);
        };

        d.showModal();
        open(from);
    });
}

// ---------- sauvegardes ----------
const KINDS = { auto: 'Automatique', manuelle: 'Manuelle', 'avant-restauration': 'Avant une restauration' };

async function backupsPage()
{
    const [b, places] = await Promise.all([api('/admin/backups'), api('/admin/places')]);
    const p = b.plan;
    const place = places.find((x) => x.id === 'backups');
    const saved = place.custom ? place.path : null;

    // null : dossier d'origine. Rien ne change avant « Enregistrer ».
    let folder = saved;
    const folderPath = el('code');
    const folderNote = el('p', { className: 'muted' });

    const showFolder = (path) =>
    {
        folder = path === place.default ? null : path;
        folderPath.textContent = folder ?? place.default;

        folderNote.textContent =
            folder === null
                ? "C'est le dossier d'origine, avec les données du serveur : si ce disque tombe en panne, les sauvegardes sont perdues aussi. Choisissez plutôt un autre disque."
                : "Si vous changez de dossier, les sauvegardes déjà faites restent dans l'ancien.";
    };

    showFolder(saved);

    const chooseFolder = guard(async () =>
    {
        const chosen = await pickFolder('Où enregistrer les sauvegardes ?', folder ?? place.default);

        if (chosen)
        {
            showFolder(chosen);
        }
    });

    const select = (value, options) =>
    {
        const s = el(
            'select',
            {},
            options.map(([v, text]) => el('option', { value: v, textContent: text })),
        );

        s.value = value;
        return s;
    };

    const hour = select(
        p.hour,
        [...Array(24).keys()].map((h) => [h, `${h} h`]),
    );

    const days = select(p.everyDays, [
        [1, 'Tous les jours'],
        [7, 'Toutes les semaines'],
        [30, 'Tous les mois'],
    ]);

    const keep = el('input', { type: 'number', min: 1, max: 100, value: p.keep, required: true });
    let enabled = p.enabled;
    const content = new Set(p.content);

    const form = el(
        'form',
        { className: 'form' },
        el(
            'div',
            { className: 'panel' },
            el('h2', { textContent: 'Sauvegarde automatique' }),
            el('p', {
                className: 'muted',
                textContent:
                    'Comptes, profils, forums, messages, réglages et images des joueurs, réunis dans un fichier .zip.',
            }),
            check('Activer la sauvegarde automatique', enabled, (e) => (enabled = e.target.checked)),
            el(
                'div',
                { className: 'trois' },
                field('Fréquence', days),
                field('Heure', hour),
                field('Nombre à conserver', keep),
            ),
            el(
                'div',
                { className: 'champ' },
                el('span', { textContent: 'Emplacement' }),
                el(
                    'div',
                    { className: 'emplacement' },
                    folderPath,
                    founder() &&
                        el(
                            'div',
                            { className: 'actions' },
                            btn('Choisir un dossier', chooseFolder),
                            btn("Dossier d'origine", () => showFolder(null)),
                        ),
                ),
                folderNote,
                place.problem && el('p', { className: 'bad', textContent: place.problem }),
            ),
        ),
        el(
            'div',
            { className: 'panel' },
            el('h2', { textContent: 'Copier aussi la bibliothèque' }),
            el('p', {
                className: 'muted',
                textContent:
                    "Une seule copie, dans le sous-dossier « contenu ». Seuls les fichiers nouveaux ou modifiés sont recopiés, et rien n'en est supprimé. Prévoyez la place nécessaire.",
            }),
            el(
                'div',
                { className: 'cases' },
                ['launchbox', 'images', 'videos', 'manuals', 'emulators', 'games', 'storage'].map((id) =>
                    check(PLACES[id][0], content.has(id), (e) =>
                        e.target.checked ? content.add(id) : content.delete(id),
                    ),
                ),
            ),
        ),
        founder() &&
            el(
                'div',
                { className: 'actions' },
                el('button', { className: 'btn main', textContent: 'Enregistrer' }),
            ),
    );

    form.onsubmit = guard(async (ev) =>
    {
        ev.preventDefault();

        // Le dossier d'abord : s'il est refusé, rien d'autre n'est enregistré.
        if (folder !== saved)
        {
            await api('/admin/places/backups', 'PUT', { path: folder });
        }

        await api('/admin/backups', 'PUT', {
            enabled,
            hour: +hour.value,
            everyDays: +days.value,
            keep: +keep.value,
            content: [...content],
        });

        toast('Sauvegarde automatique enregistrée.');
        await route(true);
    });

    if (!founder())
    {
        form.querySelectorAll('input, select').forEach((x) => (x.disabled = true));
    }

    const s = b.status;

    let etape;

    if (s.running)
    {
        etape = s.step;
    }
    else if (s.last)
    {
        etape = 'Dernière sauvegarde ' + when(s.last);
    }
    else if (s.next)
    {
        etape = `Première sauvegarde prévue ${dayName(s.next)}.`;
    }
    else
    {
        etape = 'Lancez une première sauvegarde.';
    }

    const step = el('p', {
        className: 'muted',
        textContent: etape,
    });

    const files = b.files.map((f) =>
        el(
            'div',
            { className: 'ligne' },
            el(
                'div',
                {},
                el('strong', {
                    textContent:
                        dayName(f.date).replace(/^./, (c) => c.toUpperCase()) +
                        ' à ' +
                        new Date(f.date).toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' }),
                }),
                el('small', {
                    textContent: `${KINDS[f.kind]}, ${size(f.size)}${f.encrypted ? ', chiffrée' : ''}`,
                }),
            ),
            founder() &&
                el(
                    'div',
                    { className: 'actions' },
                    el('a', {
                        className: 'btn',
                        href: '/api/admin/backups/' + f.name,
                        textContent: 'Télécharger',
                    }),
                    btn(
                        'Restaurer',
                        guard(async () =>
                        {
                            if (
                                !(await ask(
                                    "Restaurer cette sauvegarde ? Les comptes, forums, messages et réglages d'aujourd'hui seront remplacés. L'état actuel est d'abord sauvegardé, et vous devrez peut-être vous reconnecter.",
                                    'Restaurer',
                                ))
                            )
                            {
                                return;
                            }

                            const run = async (password) =>
                            {
                                await api(`/admin/backups/${f.name}/restore`, 'POST', { password });
                                toast('Sauvegarde restaurée.');
                                await start();
                            };

                            if (f.needsPassword)
                            {
                                formDialog(
                                    'Sauvegarde chiffrée',
                                    [
                                        [
                                            'password',
                                            'Mot de passe utilisé quand elle a été faite',
                                            { type: 'password', required: true, autocomplete: 'off' },
                                        ],
                                    ],
                                    'Restaurer',
                                    guard((v) => run(v.password)),
                                );
                            }
                            else
                            {
                                await run(null);
                            }
                        }),
                    ),
                    btn(
                        'Supprimer',
                        act(
                            'Sauvegarde supprimée.',
                            () => api('/admin/backups/' + f.name, 'DELETE'),
                            'Supprimer cette sauvegarde ?',
                        ),
                    ),
                ),
        ),
    );

    if (s.running)
    {
        setTimeout(() =>
        {
            if (
                location.hash === '#/backups' &&
                !$('question').open &&
                !form.contains(document.activeElement)
            )
            {
                route(true);
            }
        }, 2500);
    }

    let titreSauvegarde;

    if (s.running)
    {
        titreSauvegarde = 'Sauvegarde en cours';
    }
    else if (s.error)
    {
        titreSauvegarde = 'La dernière sauvegarde est incomplète';
    }
    else if (files.length)
    {
        titreSauvegarde = "Vos données sont à l'abri";
    }
    else
    {
        titreSauvegarde = "Rien n'est encore sauvegardé";
    }

    return [
        el('h1', { textContent: 'Sauvegardes' }),
        el(
            'div',
            { className: 'etat' + (s.error || !files.length ? ' alerte' : '') },
            el('span', { className: 'voyant' }),
            el(
                'div',
                {},
                el('h2', {
                    textContent: titreSauvegarde,
                }),
                step,
                s.error && !s.running && el('p', { textContent: s.error }),
            ),
            el(
                'div',
                { className: 'actions' },
                s.running
                    ? btn(
                        'Interrompre',
                        act('Interruption demandée.', () => api('/admin/backups/cancel', 'POST')),
                    )
                    : btn(
                        'Sauvegarder maintenant',
                        act('Sauvegarde lancée.', () => api('/admin/backups', 'POST')),
                        true,
                    ),
            ),
        ),
        locked(),
        form,
        el(
            'section',
            {},
            el('h2', { textContent: 'Sauvegardes disponibles' }),
            el('p', { className: 'muted', textContent: 'Dans ' + b.folder }),
            el('br'),
            files.length
                ? el('div', { className: 'lignes' }, files)
                : el('p', { className: 'empty', textContent: 'La première apparaîtra ici.' }),
        ),
    ];
}

// ---------- communauté ----------
async function communityPage()
{
    const c = await api('/admin/community');
    const s = c.settings;

    const save = guard(async () =>
    {
        await api('/admin/community', 'PUT', s);
        toast('Réglage enregistré.');
    });

    const days = el(
        'select',
        {
            onchange: () =>
            {
                s.messageDays = +days.value;
                save();
            },
        },
        [
            [0, 'Sans limite'],
            [30, '30 jours'],
            [90, '3 mois'],
            [365, '1 an'],
        ].map(([v, text]) => el('option', { value: v, textContent: text })),
    );

    days.value = s.messageDays;

    const edit = (f) =>
        formDialog(
            f ? 'Modifier le forum' : 'Nouveau forum',
            [
                ['name', 'Nom', { value: f?.name || '', maxLength: 50, required: true }],
                ['description', 'Description', { value: f?.description || '', maxLength: 200 }],
            ],
            'Enregistrer',
            act('Forum enregistré.', (v) =>
                api('/admin/forums' + (f ? '/' + f.id : ''), f ? 'PUT' : 'POST', {
                    ...v,
                    locked: f?.locked || false,
                }),
            ),
        );

    const row = (f, i) =>
        el(
            'div',
            { className: 'ligne' },
            el(
                'div',
                {},
                el('strong', { textContent: f.name }),
                el('small', { textContent: f.description }),
                el('small', {
                    textContent: [
                        plural(f.topics, 'sujet', 'sujets'),
                        plural(f.posts, 'message', 'messages'),
                        f.locked && 'fermé aux membres',
                    ]
                        .filter(Boolean)
                        .join(', '),
                }),
            ),
            el(
                'div',
                { className: 'actions' },
                el('a', { className: 'btn', href: '#/forum/' + f.id, textContent: 'Sujets' }),
                i > 0 &&
                    btn(
                        'Monter',
                        act('Ordre modifié.', () => api(`/admin/forums/${f.id}/move?way=-1`, 'POST')),
                    ),
                btn('Modifier', () => edit(f)),
                btn(
                    f.locked ? 'Rouvrir' : 'Fermer',
                    act(f.locked ? 'Forum rouvert.' : 'Forum fermé.', () =>
                        api('/admin/forums/' + f.id, 'PUT', {
                            name: f.name,
                            description: f.description,
                            locked: !f.locked,
                        }),
                    ),
                ),
                btn(
                    'Supprimer',
                    act(
                        'Forum supprimé.',
                        () => api('/admin/forums/' + f.id, 'DELETE'),
                        `Supprimer le forum ${f.name} ? Ses ${plural(f.topics, 'sujet', 'sujets')} seront perdus.`,
                    ),
                ),
            ),
        );

    return [
        el('h1', { textContent: 'Communauté' }),
        el('p', { className: 'muted', textContent: 'Les membres lisent et écrivent depuis le launcher.' }),
        el(
            'div',
            { className: 'stats' },
            stat(c.topics, c.topics < 2 ? 'sujet' : 'sujets'),
            stat(c.posts, 'messages de forum'),
            stat(c.messages, 'messages privés'),
            stat(c.reports.length, c.reports.length < 2 ? 'signalement' : 'signalements'),
        ),
        el(
            'div',
            { className: 'deux' },
            el(
                'section',
                { className: 'panel form' },
                el('h2', { textContent: 'Forums' }),
                check('Ouvrir les forums', s.forums, (e) =>
                {
                    s.forums = e.target.checked;
                    save();
                }),
                check('Les membres peuvent ouvrir des sujets', s.membersCreateTopics, (e) =>
                {
                    s.membersCreateTopics = e.target.checked;
                    save();
                }),
            ),
            el(
                'section',
                { className: 'panel form' },
                el('h2', { textContent: 'Messages privés' }),
                check('Autoriser les messages privés', s.messages, (e) =>
                {
                    s.messages = e.target.checked;
                    save();
                }),
                field('Durée de conservation', days),
                el('p', {
                    className: 'muted',
                    textContent:
                        "Leur contenu n'est pas consultable ici. Seuls les messages signalés par leur destinataire apparaissent dans les signalements.",
                }),
            ),
        ),
        el(
            'section',
            {},
            el('h2', { textContent: 'Liste des forums' }),
            el('div', { className: 'lignes' }, c.forums.map(row)),
            el('br'),
            btn('Nouveau forum', () => edit(null), true),
        ),
    ];
}

const pager = (base, page, pages) =>
    pages > 1 &&
    el(
        'div',
        { className: 'chips' },
        [...Array(pages).keys()].map((i) =>
            el('a', {
                className: 'btn' + (i + 1 === page ? ' main' : ''),
                href: `${base}/${i + 1}`,
                textContent: i + 1,
            }),
        ),
    );

async function forumPage(id, page)
{
    const [f, forums] = await Promise.all([api(`/forums/${id}?page=${page || 1}`), api('/forums')]);

    const editTopic = (t) =>
        formDialog(
            'Modifier le sujet',
            [
                ['title', 'Titre', { value: t.title, maxLength: 100, required: true }],
                [
                    'forumId',
                    'Forum',
                    forums
                        .toSorted((x, y) => (y.id === t.forumId) - (x.id === t.forumId))
                        .map((x) => [x.id, x.name]),
                ],
            ],
            'Enregistrer',
            act('Sujet modifié.', (v) => api('/topics/' + t.id, 'PUT', v)),
        );

    // Supprimer le premier message supprime tout le sujet.
    const removeTopic = (t) =>
        act(
            'Sujet supprimé.',
            async () => api('/posts/' + (await api(`/topics/${t.id}?page=1`)).posts[0].id, 'DELETE'),
            `Supprimer ce sujet ? « ${t.title} » et ${plural(t.posts, 'message', 'messages')} seront perdus.`,
        );

    return [
        el('a', { className: 'btn', href: '#/community', textContent: 'Retour' }),
        el('h1', { textContent: f.forum.name }),
        f.topics.length
            ? el(
                'div',
                { className: 'lignes' },
                f.topics.map((t) =>
                    el(
                        'div',
                        { className: 'ligne' },
                        el(
                            'div',
                            {},
                            el('a', { href: '#/topic/' + t.id }, el('strong', { textContent: t.title })),
                            el('small', {
                                textContent: [
                                      `${t.author.name}, ${when(t.lastDate)}`,
                                      plural(t.posts, 'message', 'messages'),
                                      t.pinned && 'épinglé',
                                      t.locked && 'fermé',
                                ]
                                    .filter(Boolean)
                                    .join(', '),
                            }),
                        ),
                        el(
                            'div',
                            { className: 'actions' },
                            btn(
                                t.pinned ? 'Désépingler' : 'Épingler',
                                act('Sujet modifié.', () =>
                                    api('/topics/' + t.id, 'PUT', { pinned: !t.pinned }),
                                ),
                            ),
                            btn(
                                t.locked ? 'Rouvrir' : 'Fermer',
                                act('Sujet modifié.', () =>
                                    api('/topics/' + t.id, 'PUT', { locked: !t.locked }),
                                ),
                            ),
                            btn('Modifier', () => editTopic(t)),
                            btn('Supprimer', removeTopic(t)),
                        ),
                    ),
                ),
            )
            : el('p', { className: 'empty', textContent: "Aucun sujet pour l'instant." }),
        pager('#/forum/' + id, f.page, f.pages),
    ];
}

async function topicPage(id, page)
{
    const t = await api(`/topics/${id}?page=${page || 1}`);
    return [
        el('a', { className: 'btn', href: '#/forum/' + t.topic.forumId, textContent: 'Retour' }),
        el('h1', { textContent: t.topic.title }),
        el(
            'div',
            { className: 'lignes' },
            t.posts.map((p, i) =>
            {
                const first = t.page === 1 && i === 0;
                return el(
                    'article',
                    { className: 'signal' },
                    el(
                        'header',
                        {},
                        face(p.author.name, p.author.color, p.author.avatar, 46),
                        el(
                            'div',
                            {},
                            el('strong', { textContent: p.author.name }),
                            el('small', { textContent: when(p.date) + (p.edited ? ', modifié' : '') }),
                        ),
                    ),
                    el('blockquote', { textContent: p.text }),
                    p.canDelete &&
                        btn(
                            first ? 'Supprimer le sujet' : 'Supprimer',
                            guard(async () =>
                            {
                                if (
                                    !(await ask(
                                        first
                                            ? 'Supprimer ce sujet et toutes ses réponses ?'
                                            : 'Supprimer ce message ?',
                                        'Supprimer',
                                    ))
                                )
                                {
                                    return;
                                }

                                await api('/posts/' + p.id, 'DELETE');
                                toast('Supprimé.');

                                if (first)
                                {
                                    location.hash = '#/forum/' + t.topic.forumId;
                                }
                                else
                                {
                                    await route(true);
                                }
                            }),
                        ),
                );
            }),
        ),
        pager('#/topic/' + id, t.page, t.pages),
    ];
}

async function reportsPage()
{
    const list = await api('/reports');
    return [
        el('h1', { textContent: 'Signalements' }),
        el('p', {
            className: 'muted',
            textContent: 'Messages de forum et messages privés que des membres ont signalés.',
        }),
        list.length
            ? el(
                'div',
                { className: 'lignes' },
                list.map((r) =>
                    el(
                        'article',
                        { className: 'signal' },
                        el(
                            'header',
                            {},
                            face(r.author.name, r.author.color, r.author.avatar, 46),
                            el(
                                'div',
                                {},
                                el('strong', { textContent: r.author.name }),
                                el('small', {
                                    textContent: `${r.kind === 'post' ? 'Forum' + (r.topicTitle ? `, « ${r.topicTitle} »` : '') : 'Message privé'}, signalé par ${r.reporter} ${when(r.date)}`,
                                }),
                            ),
                        ),
                        el('blockquote', { textContent: r.text }),
                        r.reason && el('p', { textContent: 'Motif : ' + r.reason }),
                        el(
                            'div',
                            { className: 'actions' },
                            btn(
                                'Supprimer le message',
                                act(
                                    'Message supprimé.',
                                    () => api(`/reports/${r.id}?remove=true`, 'DELETE'),
                                    'Supprimer ce message ?',
                                ),
                                true,
                            ),
                            btn(
                                'Classer sans suite',
                                act('Signalement classé.', () => api('/reports/' + r.id, 'DELETE')),
                            ),
                            r.topicId &&
                                  el('a', {
                                      className: 'btn',
                                      href: '#/topic/' + r.topicId,
                                      textContent: 'Voir le sujet',
                                  }),
                            r.author.id &&
                                  el('a', {
                                      className: 'btn',
                                      href: '#/user/' + r.author.id,
                                      textContent: 'Voir le compte',
                                  }),
                        ),
                    ),
                ),
            )
            : el('p', { className: 'empty', textContent: 'Rien à traiter.' }),
    ];
}

// ---------- comptes ----------
async function userPage(id)
{
    const p = await api('/users/' + id);
    const panels = p.canModerate || p.mine ? await accountPanels(id) : [];

    return [
        el('a', { className: 'btn', href: '#/users', textContent: 'Retour' }),
        el(
            'div',
            { className: 'account' },
            face(p.name, p.color, p.avatar, 76),
            el(
                'div',
                {},
                el('h1', { textContent: p.name }),
                el('small', { textContent: `${roleName(p)}, inscrit ${when(p.created)}` }),
            ),
        ),
        p.bio && el('p', { className: 'bio', textContent: p.bio }),
        p.canModerate && moderationPanel(p),
        ...panels,
        p.captures.length > 0 &&
            el(
                'section',
                {},
                el('h2', { textContent: 'Captures publiées' }),
                el(
                    'div',
                    { className: 'shots' },
                    p.captures.map((c) =>
                        el(
                            'div',
                            {},
                            el(
                                'a',
                                {
                                    className: 'shot',
                                    href: '/api/media/' + c.media,
                                    target: '_blank',
                                    rel: 'noopener',
                                },
                                el('img', {
                                    src: '/api/media/' + c.media,
                                    alt: c.caption || c.gameTitle || 'Capture',
                                    loading: 'lazy',
                                }),
                            ),
                            el('small', { className: 'muted', textContent: c.caption || c.gameTitle || '' }),
                            p.canModerate &&
                                btn(
                                    'Retirer',
                                    act(
                                        'Capture retirée.',
                                        () => api(`/users/${p.id}/captures/${c.media}`, 'DELETE'),
                                        'Retirer cette capture du profil ?',
                                    ),
                                ),
                        ),
                    ),
                ),
            ),
    ];
}

// ---------- configuration ----------
const changeLogin = () =>
    formDialog(
        "Changer l'identifiant",
        [
            [
                'login',
                'Nouvel identifiant',
                { value: state.login, maxLength: 30, required: true, autocomplete: 'username' },
            ],
            [
                'password',
                'Votre mot de passe',
                { type: 'password', required: true, autocomplete: 'current-password' },
            ],
        ],
        'Enregistrer',
        act('Identifiant changé. Utilisez-le à la prochaine connexion.', (v) => api('/me/login', 'POST', v)),
    );

/** Les étapes de l'installateur, dans le même ordre, avec les valeurs en service. */
async function setupPage()
{
    const [places, b, d] = await Promise.all([
        api('/admin/places'),
        api('/admin/backups'),
        api('/admin/domain'),
    ]);

    const s = state;
    const a = d.access;

    const place = (id) =>
    {
        const p = places.find((x) => x.id === id);
        return [PLACES[id][0], p.path || 'Non utilisé', p.problem];
    };

    const every = { 1: 'Chaque jour', 7: 'Chaque semaine', 30: 'Chaque mois' }[b.plan.everyDays];

    const provider =
        d.settings.name && (await api('/admin/domain/providers')).find((p) => p.id === d.settings.provider);

    let certificat;

    if (!d.settings.certificate)
    {
        certificat = 'Celui du serveur';
    }
    else if (d.status.certificateUntil)
    {
        certificat = "Let's Encrypt";
    }
    else
    {
        certificat = "Let's Encrypt, en attente";
    }

    const steps = [
        ['Bibliothèque', 'dossiers', 'Vos jeux et émulateurs', [place('emulators'), place('launchbox')]],
        [
            'Sauvegardes',
            'backups',
            'Protéger vos données',
            [
                ['Dossier', b.folder, places.find((x) => x.id === 'backups').problem],
                [
                    'Automatique',
                    b.plan.enabled ? `${every} à ${b.plan.hour} h, ${b.plan.keep} conservées` : 'Désactivée',
                ],
            ],
        ],
        [
            'Réseau',
            'server',
            'Le port du serveur',
            [
                ['Port', String(s.port)],
                !s.canEditPort && ['Modification', 'RAXO_PORT dans le fichier .env, avec Docker'],
            ],
        ],
        [
            'Accès',
            'domain',
            'Réseau local ou domaine',
            [
                ['Adresse', d.settings.name || 'Réseau local seulement', d.status.error],
                provider && ['Fournisseur', provider.name],
            ],
        ],
        [
            'Sécurité',
            'domain',
            'Certificat et chiffrement',
            [
                d.settings.name && ['Certificat', certificat],
                d.settings.name && [
                    'Backoffice',
                    a?.adminLocal ? 'Réseau local seulement' : 'Ouvert à internet',
                ],
                d.settings.name && [
                    'Invités',
                    a?.guestsLocal ? 'Réseau local seulement' : 'Acceptés depuis internet',
                ],
                d.settings.name && ['HTTPS imposé (HSTS)', d.settings.hsts ? 'Oui' : 'Non'],
                ['Sauvegardes', d.backupsEncrypted ? 'Chiffrées en AES-256' : 'Non chiffrées'],
                ['Appareils sous Windows 10', s.tls12 ? 'Acceptés (TLS 1.2)' : 'Refusés, TLS 1.3 seulement'],
            ],
            ['server', 'Régler TLS'],
        ],
        [
            'Administrateur',
            'server',
            'Votre compte',
            [
                ['Identifiant', s.login],
                ['Mot de passe', 'Défini'],
            ],
            null,
        ],
    ];

    return [
        el('h1', { textContent: 'Configuration' }),
        el('p', {
            className: 'muted',
            textContent:
                "Tout ce que l'installateur a demandé, dans le même ordre, modifiable sans réinstaller." +
                (s.canEditPort
                    ? ''
                    : ' Sous Docker, le port fait exception : il se règle par RAXO_PORT dans le fichier .env.'),
        }),
        locked(),
        el(
            'ol',
            { className: 'parcours' },
            steps.map(([name, page, hint, rows, extra]) =>
            {
                const bad = rows.some((r) => r && r[2]);
                return el(
                    'li',
                    { className: bad ? 'bad-step' : '' },
                    el(
                        'div',
                        { className: 'panel' },
                        el(
                            'header',
                            {},
                            el(
                                'div',
                                {},
                                el('h2', { textContent: name }),
                                el('p', { className: 'muted', textContent: hint }),
                            ),
                            el(
                                'div',
                                { className: 'actions' },
                                extra &&
                                    el('a', {
                                        className: 'btn',
                                        href: '#/' + extra[0],
                                        textContent: extra[1],
                                    }),
                                name === 'Administrateur' && btn("Changer l'identifiant", changeLogin),
                                el('a', {
                                    className: 'btn main',
                                    href: '#/' + page,
                                    textContent: name === 'Administrateur' ? 'Mot de passe' : 'Modifier',
                                }),
                            ),
                        ),
                        facts(rows),
                        rows
                            .filter((r) => r && r[2])
                            .map((r) => el('p', { className: 'bad', textContent: r[2] })),
                    ),
                );
            }),
        ),
    ];
}

// ---------- serveur ----------
/** Mises à jour publiées sur GitHub. Le paquet du serveur contient aussi le launcher et l'app Android, qui ont leurs propres versions. */
function updatePanel(u)
{
    let enabled = u.plan.enabled;
    let etat = "RaxoShare est à jour, ou aucune version plus récente n'a encore été vue.";
    let conseil = "Le serveur s'arrête quelques instants. Les launchers et l'app Android se mettent ensuite à jour depuis lui.";

    const hour = el(
        'select',
        {},
        [...Array(24).keys()].map((h) => el('option', { value: h, textContent: `${h} h` })),
    );

    hour.value = u.plan.hour;

    if (u.running)
    {
        etat = `Mise à jour en cours : ${u.step || 'démarrage'}…`;
    }
    else if (u.available)
    {
        etat = `RaxoShare ${u.available} est disponible.`;
    }

    if (!u.canInstall)
    {
        conseil =
            'Ce serveur ne peut pas se mettre à jour lui-même. Avec Docker, récupérez la nouvelle version du projet, puis lancez « docker compose up -d --build ». Sinon, lancez le nouvel installateur.';
    }

    const save = guard(async (ev) =>
    {
        ev.preventDefault();
        await api('/admin/updates', 'PUT', { enabled, hour: +hour.value });
        toast('Mises à jour enregistrées.');
        await route(true);
    });

    const form = el(
        'form',
        { className: 'panel form', onsubmit: save },
        el('h2', { textContent: 'Mises à jour' }),
        el('p', {}, el('strong', { textContent: etat })),
        u.error && el('p', { className: 'bad', textContent: u.error }),
        facts([
            ['Version du backoffice', u.version],
            ['Dernière vérification', u.checked ? when(u.checked) : 'Pas encore faite'],
            u.next && ['Installation prévue', new Date(u.next).toLocaleString('fr-FR', { dateStyle: 'long', timeStyle: 'short' })],
        ]),
        u.canInstall && check('Installer automatiquement', enabled, (e) => (enabled = e.target.checked)),
        u.canInstall && field('Heure', hour),
        el('p', { className: 'muted', textContent: conseil }),
    );

    if (!founder())
    {
        form.querySelectorAll('input, select').forEach((x) => (x.disabled = true));
    }

    form.append(
        el(
            'div',
            { className: 'actions' },
            founder() && u.canInstall && el('button', { className: 'btn', textContent: 'Enregistrer' }),
            btn(
                'Vérifier maintenant',
                act('Vérification terminée.', () => api('/admin/updates/check', 'POST')),
            ),
            u.page &&
                el('a', {
                    className: 'btn',
                    href: u.page,
                    target: '_blank',
                    rel: 'noreferrer',
                    textContent: 'Voir les nouveautés',
                }),
            founder() &&
                u.canInstall &&
                u.available &&
                !u.running &&
                btn('Installer maintenant', ouvrirMiseAJour, true),
            u.running && btn('Voir la progression', ouvrirMiseAJour, true),
        ),
    );

    return form;
}

async function serverPage()
{
    const s = state;
    const updates = await api('/admin/updates');

    const save = (path, read, message) =>
        guard(async (ev) =>
        {
            ev.preventDefault();
            await api(path, 'PUT', read());
            toast(message);
            await refresh();
            await route(true);
        });

    const name = el('input', { value: info.name, maxLength: 40, required: true });

    const welcome = el('textarea', {
        value: info.welcome,
        maxLength: 300,
        placeholder: 'Bienvenue chez nous !',
    });

    const port = el('input', { type: 'number', min: 1, max: 65535, value: s.port, required: true });
    let tls12 = s.tls12;

    const old = el('input', { type: 'password', autocomplete: 'current-password', required: true });

    const next = el('input', {
        type: 'password',
        autocomplete: 'new-password',
        minLength: 10,
        required: true,
    });

    const restart = guard(async () =>
    {
        if (
            !(await ask(
                'Redémarrer le serveur ? Les téléchargements en cours seront interrompus, puis reprendront.',
                'Redémarrer',
            ))
        )
        {
            return;
        }

        await api('/admin/restart', 'POST');
        toast('Redémarrage en cours. Si le port a changé, ouvrez la nouvelle adresse.');
    });

    const network = el(
        'form',
        {
            className: 'panel form',
            onsubmit: save(
                '/admin/network',
                () => ({ port: +port.value, tls12 }),
                'Réseau enregistré. Redémarrez le serveur pour appliquer.',
            ),
        },
        el('h2', { textContent: 'Réseau' }),
        field('Port', port),
        check('Accepter les appareils sous Windows 10 (TLS 1.2)', tls12, (e) => (tls12 = e.target.checked)),
        el('p', {
            className: 'muted',
            textContent: s.canEditPort
                ? "Un nouveau port change l'adresse du serveur : il faudra la ressaisir dans chaque launcher."
                : 'Avec Docker, le port se règle par RAXO_PORT dans le fichier .env, à côté de compose.yaml. Lancez ensuite « docker compose up -d » dans ce dossier.',
        }),
        founder() &&
            el(
                'div',
                { className: 'actions' },
                el('button', { className: 'btn', textContent: 'Enregistrer' }),
                btn('Redémarrer le serveur', restart, s.restartNeeded),
            ),
    );

    const identity = el(
        'form',
        {
            className: 'panel form',
            onsubmit: save(
                '/admin/identity',
                () => ({ name: name.value, welcome: welcome.value }),
                'Présentation enregistrée.',
            ),
        },
        el('h2', { textContent: 'Présentation' }),
        field('Nom du serveur', name),
        field("Message d'accueil, affiché sur le site", welcome),
        founder() && el('div', {}, el('button', { className: 'btn', textContent: 'Enregistrer' })),
    );

    if (!founder())
    {
        [identity, network].forEach((f) =>
            f.querySelectorAll('input, textarea').forEach((x) => (x.disabled = true)),
        );
    }
    else if (!s.canEditPort)
    {
        port.disabled = true;
    }

    const password = el(
        'form',
        { className: 'panel form' },
        el('h2', { textContent: 'Votre compte administrateur' }),
        facts([['Identifiant', s.login]]),
        el('div', {}, btn("Changer l'identifiant", changeLogin)),
        field('Mot de passe actuel', old),
        field('Nouveau mot de passe (10 caractères au moins)', next),
        el('div', {}, el('button', { className: 'btn', textContent: 'Changer le mot de passe' })),
    );

    password.onsubmit = guard(async (ev) =>
    {
        ev.preventDefault();
        await api('/me/password', 'POST', { current: old.value, new: next.value });
        password.reset();
        toast('Mot de passe changé.');
    });

    return [
        el('h1', { textContent: 'Serveur' }),
        locked(),
        el(
            'div',
            { className: 'deux' },
            identity,
            network,
            updatePanel(updates),
            password,
            el(
                'section',
                { className: 'panel form' },
                el('h2', { textContent: 'Connexion des appareils' }),
                s.addresses.length > 0 &&
                    el(
                        'div',
                        {},
                        s.addresses.map((a) => el('div', { textContent: a })),
                    ),
                el('p', {
                    className: 'muted',
                    textContent:
                        "Empreinte du certificat. Elle doit être identique à celle qu'affiche le launcher à sa première connexion.",
                }),
                el('div', { className: 'empreinte', textContent: s.fingerprint }),
            ),
        ),
    ];
}

// ---------- navigation ----------
const NAV = [
    [
        'status',
        'Tableau de bord',
        'M4 13.4h6.4V4H4zM13.6 20H20v-9.4h-6.4zM4 20h6.4v-3.4H4zM13.6 7.4H20V4h-6.4z',
    ],
    ['/vitrine.html', 'Accueil et Store', 'M3.6 5h16.8v14H3.6zM3.6 9.4h16.8M9.4 9.4V19'],
    ['dossiers', 'Dossiers et fichiers partagés', FOLDER],
    ['emulateurs', 'Émulateurs', ICONE_EMULATEURS],
    ['envois', 'Envois aux PC', ICONE_ENVOIS],
    ['external', 'API Externe', PLACES.images[2]],
    ['backups', 'Sauvegardes', PLACES.backups[2]],
    [
        'users',
        'Comptes',
        'M9 11a3.6 3.6 0 1 0 0-7.2A3.6 3.6 0 0 0 9 11zM2.6 20a6.4 6.4 0 0 1 12.8 0M16 4.2a3.4 3.4 0 0 1 0 6.4M18 14.4a6 6 0 0 1 3.4 5.6',
    ],
    ['roles', 'Rôles', 'M12 3.2 19.4 6v5.6c0 4.4-3 7.6-7.4 9.2-4.4-1.6-7.4-4.8-7.4-9.2V6zM9 11.8l2.2 2.2 4-4.4'],
    [
        'access',
        'Accès',
        'M8.4 15.6a4.4 4.4 0 1 0-4.4-4.4 4.4 4.4 0 0 0 4.4 4.4zM12.8 11.2h7.6v3.4M16.8 11.2v2.6',
    ],
    ['community', 'Communauté', 'M4 5h16v11.4H11L6.6 20v-3.6H4zM8 9.2h8M8 12.4h5'],
    ['reports', 'Signalements', 'M5.4 20.6V4h11.2l-1.8 4 1.8 4H5.4'],
    ['domain', 'Domaine et sécurité', GLOBE],
    ['setup', 'Configuration', 'M5 6.4h.1M5 12h.1M5 17.6h.1M9.4 6.4H20M9.4 12H20M9.4 17.6H20'],
    ['server', 'Serveur', 'M4 4.6h16v6H4zM4 13.4h16v6H4zM7.4 7.6h.1M7.4 16.4h.1'],
    [
        'database',
        'Base de données',
        'M12 9.4c4.2 0 7.4-1.3 7.4-3s-3.2-3-7.4-3-7.4 1.3-7.4 3 3.2 3 7.4 3zM4.6 6.4v11.2c0 1.7 3.2 3 7.4 3s7.4-1.3 7.4-3V6.4M4.6 12c0 1.7 3.2 3 7.4 3s7.4-1.3 7.4-3',
    ],
    ['log', 'Journal', 'M12 21a9 9 0 1 0-9-9M3 7.4V12h4.6M12 7.4V12l3 2'],
];

const PAGES = {
    setup: setupPage,
    status: statusPage,
    dossiers: foldersPage,
    dossier: folderPage,
    emulateurs: emulateursPage,
    envois: envoisPage,
    external: externalPage,
    roles: rolesPage,
    database: databasePage,
    backups: backupsPage,
    community: communityPage,
    forum: forumPage,
    topic: topicPage,
    reports: reportsPage,
    server: serverPage,
    domain: domainPage,
    user: userPage,
    users: async () => [el('h1', { textContent: 'Comptes' }), ...(await adminUsers())],
    access: async () => [el('h1', { textContent: 'Accès' }), ...(await adminAccess())],
    log: async () => [el('h1', { textContent: 'Journal' }), ...(await adminLog())],
};

const PARENT = { forum: 'community', topic: 'community', user: 'users', dossier: 'dossiers' };
/** Anciennes adresses, réunies dans une seule page. */
const MOVED = {
    places: '#/dossiers',
    shares: '#/dossiers',
    content: '#/dossiers',
    games: '#/dossiers/jeux',
    visuals: '#/external',
    services: '#/external',
};

function renderNav()
{
    const page = location.hash.split('/')[1] || 'status';
    const on = PARENT[page] || page;

    $('nav').replaceChildren(
        ...NAV.map(([id, name, d]) =>
        {
            const a = el(
                'a',
                { href: id[0] === '/' ? id : '#/' + id },
                icon(d),
                name,
                id === 'reports' &&
                    state.reports > 0 &&
                    el('span', { className: 'pastille', textContent: state.reports }),
            );

            if (id === on)
            {
                a.setAttribute('aria-current', 'page');
            }

            return a;
        }),
    );

    const out = el(
        'button',
        { type: 'button', title: 'Se déconnecter', ariaLabel: 'Se déconnecter', onclick: logout },
        icon('M10 4.4H6A1.6 1.6 0 0 0 4.4 6v12A1.6 1.6 0 0 0 6 19.6h4M15 8l4 4-4 4M19 12H9.4'),
    );

    $('who').replaceChildren(
        face(me.name, me.color, me.avatar, 42),
        el('div', {}, el('strong', { textContent: me.name }), el('small', { textContent: roleName(me) })),
        out,
    );

    $('version').textContent = `Backoffice ${info.version}`;
    afficherBandeau();
}

async function refresh()
{
    [info, me, state] = await Promise.all([api('/info'), api('/me'), api('/admin/status')]);
    renderNav();
}

async function route(force)
{
    const [, name = 'status', ...args] = location.hash.split('/');
    const page = Object.hasOwn(PAGES, name) ? name : 'status';
    const key = location.hash;

    if (Object.hasOwn(MOVED, name))
    {
        return location.replace(MOVED[name]);
    }

    if (name === 'share')
    {
        return location.replace(
            folderLink(PLACES[args[0]] ? args[0] : 'share:' + args[0], decodeURIComponent(args[1] || '')),
        );
    }

    const same = current === key;
    current = key;
    let body;

    try
    {
        if (force || page === 'status')
        {
            await refresh();
        }
        else
        {
            renderNav();
        }

        body = await PAGES[page](...args);
    }
    catch (e)
    {
        if (e.status === 401)
        {
            return;
        }

        body = [el('p', { className: 'empty', textContent: e.message })];
    }

    if (current !== key)
    {
        return;
    } // une autre page a été ouverte entre-temps

    const y = scrollY;
    $('main').replaceChildren(el('div', { className: 'page' }, ...body.filter(Boolean)));
    scrollTo(0, same ? y : 0);
}

addEventListener('hashchange', () =>
{
    if (!$('shell').hidden)
    {
        for (const id of ['sheet', 'question'])
        {
            if ($(id).open)
            {
                $(id).close();
            }
        }

        route();
    }
});

/** Le tableau de bord et les compteurs se tiennent à jour. */
async function poll()
{
    clearTimeout(timer);

    if (!document.hidden)
    {
        try
        {
            if (current === '#/status' || current === '')
            {
                await route(true);
            }
            else
            {
                await refresh();
            }
        }
        catch
        {
            /* nouvel essai au prochain passage */
        }
    }

    if (!$('shell').hidden)
    {
        timer = setTimeout(poll, 20000);
    }
}

async function start()
{
    me = await api('/me');

    if (!atLeast('admin'))
    {
        await api('/logout', 'POST');
        throw new Error("Ce compte n'a pas accès au backoffice. Utilisez le launcher pour jouer.");
    }

    $('auth').hidden = true;
    $('shell').hidden = false;
    await route(true);
    clearTimeout(timer);
    timer = setTimeout(poll, 20000);
}

(async () =>
{
    info = await api('/info');

    if (info.needsSetup)
    {
        return signedOut();
    }

    try
    {
        await start();
    }
    catch (e)
    {
        signedOut(e.status === 401 ? '' : e.message);
    }
})();
