'use strict';

/* Backoffice : rôles, données d'un compte et base de données. Le serveur vérifie les droits de chaque action. */

/** Choix parmi des boutons. Le choix se lit dans value, comme pour un champ. */
function choices(label, list, value, draw)
{
    const box = el('div', { className: 'nuancier', value });
    box.setAttribute('role', 'group');
    box.setAttribute('aria-label', label);

    const buttons = list.map(([id, name]) =>
    {
        const b = el('button', {
            type: 'button',
            title: name,
            ariaLabel: name,
            ariaPressed: String(id === value),
            onclick: () =>
            {
                box.value = id;
                buttons.forEach((x) => (x.ariaPressed = String(x === b)));
            },
        });

        draw(b, id);
        return b;
    });

    box.append(...buttons);
    return box;
}

const COLOR_NAMES = {
    '#c9300f': 'Rouge',
    '#a3216b': 'Rose',
    '#6b3fa0': 'Violet',
    '#2f55b5': 'Bleu',
    '#0f6d7c': 'Turquoise',
    '#1d6b45': 'Vert',
    '#8a5a00': 'Ocre',
    '#4a5560': 'Gris',
};

const colorChoice = (colors, value) =>
    choices(
        'Couleur',
        colors.map((c) => [c, COLOR_NAMES[c] || c]),
        value,
        (b, c) => (b.style.background = c),
    );

// ---------- rôles ----------
const RIGHTS = {
    founder: 'Tous les droits, y compris les réglages du serveur.',
    admin: 'Backoffice, comptes, forums, accueil et Store. Pas les réglages du serveur.',
    moderator: 'Signalements, forums, profils et suspensions de 24 h. Pas de backoffice.',
    member: 'Joue, écrit et publie. Aucun pouvoir sur les autres comptes.',
};

async function rolesPage()
{
    const a = await api('/admin/roles');
    const iconPath = (id) => (a.icons.find((i) => i.id === id) || a.icons.at(-1)).path;

    const edit = (r) =>
    {
        const color = colorChoice(a.colors, r?.color || a.colors[0]);

        const picture = choices(
            'Icône',
            a.icons.map((i) => [i.id, i.name]),
            r?.icon || 'etoile',
            (b, id) => b.append(icon(iconPath(id))),
        );

        // Le premier choix d'une liste est celui affiché : les droits actuels passent devant.
        const levels = ['member', 'moderator', 'admin']
            .toSorted((x, y) => (y === r?.level) - (x === r?.level))
            .map((l) => [l, ROLES[l]]);

        formDialog(
            r ? `Modifier le rôle ${r.name}` : 'Nouveau rôle',
            [
                ['name', 'Nom', { value: r?.name || '', maxLength: 30, required: true }],
                ['color', 'Couleur', color],
                ['icon', 'Icône', picture],
                ...(r?.system ? [] : [['level', 'Mêmes droits que', levels]]),
            ],
            r ? 'Enregistrer' : 'Créer le rôle',
            act(r ? 'Rôle modifié.' : 'Rôle créé. Donnez-le depuis la page Comptes.', (v) =>
                api('/admin/roles' + (r ? '/' + r.id : ''), r ? 'PUT' : 'POST', { level: r?.level, ...v }),
            ),
        );
    };

    const removeQuestion = (r) =>
    {
        let text = `Supprimer le rôle ${r.name} ?`;

        if (r.members)
        {
            text += ` ${plural(r.members, 'compte reprendra', 'comptes reprendront')} le rôle ${ROLES[r.level]}, avec les mêmes droits.`;
        }

        return text;
    };

    const row = (r) =>
        el(
            'div',
            { className: 'ligne' },
            el(
                'div',
                {},
                insigne({ name: r.name, color: r.color, icon: iconPath(r.icon) }),
                el('small', {
                    textContent: (r.system ? '' : `Mêmes droits que ${ROLES[r.level]}. `) + RIGHTS[r.level],
                }),
                el('small', { textContent: r.members ? plural(r.members, 'compte', 'comptes') : 'Aucun compte' }),
            ),
            founder() &&
                el(
                    'div',
                    { className: 'actions' },
                    btn('Modifier', () => edit(r)),
                    r.system
                        ? btn(
                            "Rétablir l'original",
                            act(
                                'Rôle rétabli.',
                                () => api('/admin/roles/' + r.id, 'DELETE'),
                                `Rétablir le nom, la couleur et l'icône d'origine du rôle ${r.name} ?`,
                            ),
                        )
                        : btn(
                            'Supprimer',
                            act('Rôle supprimé.', () => api('/admin/roles/' + r.id, 'DELETE'), removeQuestion(r)),
                        ),
                ),
        );

    const created = a.roles.filter((r) => !r.system);

    return [
        el('h1', { textContent: 'Rôles' }),
        el('p', {
            className: 'muted',
            textContent:
                "Un rôle donne un nom, une couleur, une icône et des droits. Il s'affiche sur le profil et dans les forums. Pour le donner à quelqu'un, ouvrez la page Comptes.",
        }),
        !founder() && el('p', { className: 'muted', textContent: 'Seul un fondateur peut modifier les rôles.' }),
        founder() && el('div', { className: 'actions' }, btn('Nouveau rôle', () => edit(null), true)),
        el(
            'section',
            {},
            el('h2', { textContent: 'Rôles créés' }),
            created.length
                ? el('div', { className: 'lignes' }, created.map(row))
                : el('p', { className: 'empty', textContent: "Aucun pour l'instant." }),
        ),
        el(
            'section',
            {},
            el('h2', { textContent: "Rôles d'origine" }),
            el('p', {
                className: 'muted',
                textContent: 'Leurs droits sont fixes et ils ne se suppriment pas, mais leur apparence se change.',
            }),
            el('br'),
            el('div', { className: 'lignes' }, a.roles.filter((r) => r.system).map(row)),
        ),
    ];
}

// ---------- données d'un compte ----------
const deviceRow = (d, withOwner) =>
    el(
        'div',
        { className: 'ligne' },
        el(
            'div',
            {},
            el('strong', { textContent: d.name }),
            el('small', {
                textContent: [
                    withOwner && (d.owner || 'Invité'),
                    d.online ? 'en ligne' : d.lastSeen && 'vue ' + when(d.lastSeen),
                ]
                    .filter(Boolean)
                    .join(', '),
            }),
        ),
        d.canRemove &&
            el(
                'div',
                { className: 'actions' },
                btn(
                    'Déconnecter',
                    act(
                        'Machine déconnectée.',
                        () => api('/admin/devices/' + d.id, 'DELETE'),
                        `Déconnecter ${d.name} ? Il faudra s'y identifier de nouveau. Les jeux installés restent en place.`,
                    ),
                ),
            ),
    );

function playedGame(id, g)
{
    const path = `/admin/users/${id}/games/${encodeURIComponent(g.gameId)}`;

    const minutes = {
        type: 'number',
        min: 1,
        max: 6000000,
        value: Math.max(1, Math.round(g.seconds / 60)),
        required: true,
    };

    return el(
        'div',
        { className: 'ligne' },
        el(
            'div',
            {},
            el('strong', { textContent: g.title }),
            el('small', {
                textContent: `${g.platform}, ${time(g.seconds)}, ${plural(g.count, 'partie', 'parties')}, ${when(g.last)}`,
            }),
        ),
        el(
            'div',
            { className: 'actions' },
            btn('Corriger le temps', () =>
                formDialog(
                    `Temps de jeu sur ${g.title}`,
                    [['minutes', 'Durée totale, en minutes', minutes]],
                    'Enregistrer',
                    act('Temps de jeu corrigé.', (v) => api(path, 'PUT', { seconds: v.minutes * 60 })),
                ),
            ),
            btn(
                'Retirer',
                act(
                    "Jeu retiré de l'historique.",
                    () => api(path, 'PUT', { seconds: 0 }),
                    `Retirer ${g.title} de l'historique ? Le temps de jeu et les parties sont effacés. Le jeu reste installé.`,
                ),
            ),
        ),
    );
}

async function accountPanels(id)
{
    const [a, roles] = await Promise.all([api('/admin/users/' + id), api('/admin/roles')]);

    const login = el('input', { value: a.login, maxLength: 30, required: true, autocomplete: 'off', disabled: a.mine });
    const name = el('input', { value: a.name, maxLength: 30, required: true, autocomplete: 'off' });
    const bio = el('textarea', { value: a.bio, maxLength: 500 });
    const color = colorChoice(roles.colors, a.color);

    const form = el(
        'form',
        { className: 'panel form' },
        el('h2', { textContent: 'Informations du compte' }),
        el('div', { className: 'trois' }, field('Identifiant de connexion', login), field('Nom affiché', name)),
        a.mine &&
            el('p', {
                className: 'muted',
                textContent: 'Votre identifiant se change dans la page Serveur, avec votre mot de passe.',
            }),
        field('Présentation', bio),
        el('div', { className: 'champ' }, el('span', { textContent: 'Couleur' }), color),
        check('Visible en ligne', a.visible, (e) => (a.visible = e.target.checked)),
        check('Montre son activité et son temps de jeu', a.showActivity, (e) => (a.showActivity = e.target.checked)),
        el('div', {}, el('button', { className: 'btn main', textContent: 'Enregistrer' })),
    );

    form.onsubmit = guard(async (ev) =>
    {
        ev.preventDefault();

        await api('/admin/users/' + id, 'PUT', {
            login: login.value,
            name: name.value,
            bio: bio.value,
            color: color.value,
            visible: a.visible,
            showActivity: a.showActivity,
        });

        toast('Compte enregistré.');
        await route(true);
    });

    let games;

    if (a.gamesHidden)
    {
        games = el('p', {
            className: 'empty',
            textContent: 'Ce membre cache son activité. Seul un fondateur peut la voir.',
        });
    }
    else if (a.games.length)
    {
        games = el('div', { className: 'lignes' }, a.games.map((g) => playedGame(id, g)));
    }
    else
    {
        games = el('p', { className: 'empty', textContent: 'Aucune partie enregistrée.' });
    }

    return [
        form,
        el(
            'section',
            {},
            el('h2', { textContent: 'Machines' }),
            a.devices.length
                ? el('div', { className: 'lignes' }, a.devices.map((d) => deviceRow(d, false)))
                : el('p', { className: 'empty', textContent: 'Aucune machine associée.' }),
        ),
        el('section', {}, el('h2', { textContent: 'Temps de jeu' }), games),
    ];
}

// ---------- base de données ----------
async function databasePage()
{
    const d = await api('/admin/database');

    const row = (count, name, help, ...actions) =>
        el(
            'div',
            { className: 'ligne' },
            el(
                'div',
                {},
                el('strong', { textContent: `${name} : ${count.toLocaleString('fr-FR')}` }),
                el('small', { textContent: help }),
            ),
            el('div', { className: 'actions' }, actions),
        );

    const link = (page, text = 'Gérer') => el('a', { className: 'btn', href: '#/' + page, textContent: text });

    const clear = (part, text, done, question) =>
        founder() && btn(text, act(done, () => api('/admin/database/' + part, 'DELETE'), question));

    const group = (title, ...rows) =>
        el('section', {}, el('h2', { textContent: title }), el('div', { className: 'lignes' }, rows));

    return [
        el('h1', { textContent: 'Base de données' }),
        el('p', {
            className: 'muted',
            textContent:
                "Les comptes, la communauté et les machines enregistrés par RaxoShare, et où les modifier. Avant une suppression importante, lancez une sauvegarde : c'est le seul moyen de revenir en arrière.",
        }),
        el('div', { className: 'actions' }, link('backups', 'Ouvrir les sauvegardes')),
        group(
            'Personnes',
            row(d.accounts, 'Comptes', 'Identifiant, nom, présentation, rôle, mot de passe.', link('users')),
            row(d.roles, 'Rôles', 'Nom, couleur, icône et droits.', link('roles')),
            row(d.plays, 'Parties jouées', 'Ouvrez un compte pour corriger son temps de jeu.', link('users')),
            row(d.captures, "Captures d'écran", 'Ouvrez un compte pour retirer ses captures.', link('users')),
            row(d.sessions, 'Connexions actives', 'Launchers et navigateurs, invités compris.'),
        ),
        group(
            'Communauté',
            row(d.forums, 'Forums', 'Nom, description, ordre, fermeture.', link('community')),
            row(d.topics, 'Sujets', 'Titre, forum, épinglage, fermeture, suppression.', link('community')),
            row(d.posts, 'Messages de forum', 'Ouvrez un sujet pour en supprimer.', link('community')),
            row(d.reports, 'Signalements', 'À traiter ou à classer.', link('reports')),
            row(
                d.messages,
                'Messages privés',
                'Leur contenu reste privé : ils peuvent être supprimés, pas lus.',
                d.messages > 0 &&
                    clear(
                        'messages',
                        'Tout supprimer',
                        'Messages privés supprimés.',
                        'Supprimer tous les messages privés de tous les membres ? Cette action est définitive.',
                    ),
            ),
        ),
        group(
            'Serveur',
            row(
                d.log,
                'Journal',
                "Actions de l'équipe, 500 au maximum.",
                link('log', 'Consulter'),
                clear('log', 'Vider', 'Journal vidé.', 'Vider le journal ? Cette action est définitive.'),
            ),
        ),
        d.devices.length
            ? group(`Machines (${d.devices.length})`, ...d.devices.map((x) => deviceRow(x, true)))
            : el('p', { className: 'empty', textContent: 'Aucune machine connue.' }),
    ];
}
