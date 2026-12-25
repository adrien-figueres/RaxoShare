'use strict';
/* Rôles, modération et backoffice. L'affichage suit les droits, mais c'est le serveur qui les vérifie. */
const ROLES = { founder: 'Fondateur', admin: 'Administrateur', moderator: 'Modérateur', member: 'Membre' };
const RANK = { founder: 4, admin: 3, moderator: 2, member: 1 };
const atLeast = (role) => (RANK[me.role] || 0) >= RANK[role];
/** Nom du rôle, sauf pour un simple membre. */
const staff = (role) => (role === 'member' ? '' : ROLES[role]);
const roleName = (x) => x.badge?.name || ROLES[x.role];

/** Nom du rôle dans une pastille de sa couleur, avec son icône. */
function insigne(badge)
{
    const ns = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(ns, 'svg');
    const path = document.createElementNS(ns, 'path');

    svg.setAttribute('viewBox', '0 0 24 24');
    svg.setAttribute('aria-hidden', 'true');
    path.setAttribute('d', badge.icon);
    svg.append(path);

    const pill = el('span', { className: 'insigne' }, svg, badge.name);
    pill.style.background = badge.color;
    return pill;
}

const suspendedText = (until) =>
{
    if (new Date(until).getFullYear() > 9000)
    {
        return 'Suspendu sans date de fin';
    }

    return (
        "Suspendu jusqu'au " +
        new Date(until).toLocaleString('fr-FR', {
            day: 'numeric',
            month: 'long',
            hour: '2-digit',
            minute: '2-digit',
        })
    );
};

/** Action suivie d'un message, puis page rechargée. */
const act = (message, run, question) =>
    guard(async (value) =>
    {
        if (question && !(await ask(question)))
        {
            return;
        }

        await run(value);
        toast(message);
        await route(true);
    });

function askSuspend(id, name)
{
    const path = `/users/${id}/suspension`;

    const choices = [
        ['24 heures', 24],
        ...(atLeast('admin')
            ? [
                ['7 jours', 168],
                ['30 jours', 720],
                ['Sans date de fin', null],
            ]
            : []),
    ];

    $('sheet').className = 'ask';
    $('sheet').ariaLabel = `Suspendre ${name}`;

    $('sheet').replaceChildren(
        el('h2', { textContent: `Suspendre ${name} ?` }),
        el('p', {
            className: 'muted',
            textContent:
                'Cette personne ne pourra plus se connecter pendant ce temps. Son profil et ses jeux installés sont conservés.',
        }),
        el(
            'div',
            { className: 'actions' },
            choices.map(([text, hours]) =>
                btn(
                    text,
                    act(`${name} est suspendu.`, () => api(path, 'PUT', { hours })),
                ),
            ),
            btn('Annuler', () => $('sheet').close()),
        ),
    );

    $('sheet').showModal();
}

const suspendButton = (u) =>
{
    if (u.suspendedUntil)
    {
        return (
            atLeast('admin') &&
            btn(
                'Lever la suspension',
                act('Suspension levée.', () => api(`/users/${u.id}/suspension`, 'DELETE')),
            )
        );
    }

    return btn('Suspendre', () => askSuspend(u.id, u.name));
};

/** Outils affichés sur le profil d'un compte que l'on peut modérer. */
function moderationPanel(p)
{
    const remove = (text, part, question) =>
        btn(
            text,
            act('Modération enregistrée.', () => api(`/users/${p.id}/profile/${part}`, 'DELETE'), question),
        );

    return el(
        'section',
        { className: 'panel' },
        el('h2', { textContent: 'Modération' }),
        p.suspendedUntil && el('p', { className: 'bad', textContent: suspendedText(p.suspendedUntil) + '.' }),
        el(
            'div',
            { className: 'actions' },
            remove('Remplacer le nom', 'name', `Remplacer le nom de ${p.name} par un nom neutre ?`),
            p.avatar && remove('Retirer la photo', 'avatar', `Retirer la photo de ${p.name} ?`),
            p.banner && remove('Retirer la bannière', 'banner', `Retirer la bannière de ${p.name} ?`),
            p.bio && remove('Effacer la présentation', 'bio', `Effacer la présentation de ${p.name} ?`),
            p.showcases.length > 0 &&
                remove('Retirer les vitrines', 'showcases', `Retirer toutes les vitrines de ${p.name} ?`),
            suspendButton(p),
        ),
    );
}

// ---------- backoffice ----------
const ADMIN_TABS = {
    users: ['Comptes', adminUsers],
    access: ['Accès', adminAccess],
    log: ['Journal', adminLog],
};

async function adminPage(arg)
{
    const tab = Object.hasOwn(ADMIN_TABS, arg || '') ? arg : 'users';

    const tabs = el(
        'nav',
        { className: 'chips', ariaLabel: 'Rubriques du backoffice' },
        Object.entries(ADMIN_TABS).map(([id, [name]]) =>
        {
            const a = el('a', {
                className: 'btn' + (id === tab ? ' main' : ''),
                href: '#/admin/' + id,
                textContent: name,
            });

            if (id === tab)
            {
                a.setAttribute('aria-current', 'page');
            }

            return a;
        }),
    );

    return [el('h1', { textContent: 'Backoffice' }), tabs, ...(await ADMIN_TABS[tab][1]())];
}

async function adminUsers()
{
    const a = await api('/admin');
    const list = el('div', { className: 'accounts' });

    const stat = (n, one, many) => el('div', {}, el('strong', { textContent: n }), n < 2 ? one : many);
    const count = (f) => a.users.filter(f).length;

    const given = a.roles.filter((r) => a.assignable.includes(r.level));

    function row(u)
    {
        const role = el(
            'select',
            { ariaLabel: `Rôle de ${u.name}` },
            given.map((r) => el('option', { value: r.id, textContent: r.name })),
        );

        role.value = u.roleId;

        role.onchange = guard(async () =>
        {
            let text;

            if (role.value === 'founder')
            {
                text = `Nommer ${u.name} fondateur ? Cette personne aura tous les droits, y compris sur votre compte.`;
            }
            else
            {
                text = `Donner le rôle ${role.selectedOptions[0].textContent} à ${u.name} ?`;
            }

            if (!(await ask(text)))
            {
                role.value = u.roleId;
                return;
            }

            try
            {
                await api(`/admin/users/${u.id}/role`, 'PUT', { role: role.value });
                toast('Rôle modifié.');
            }
            finally
            {
                await route(true);
            }
        });

        const facts = [
            u.login,
            u.online && 'en ligne',
            plural(u.devices, 'machine', 'machines'),
            plural(u.captures, 'capture', 'captures'),
            'inscrit ' + when(u.created),
        ]
            .filter(Boolean)
            .join(', ');

        return el(
            'article',
            { className: 'account' },
            face(u.name, u.color, u.avatar, 52),
            el(
                'div',
                {},
                el('a', { href: '#/user/' + u.id, textContent: u.name }),
                u.badge && insigne(u.badge),
                el('small', { textContent: facts }),
                u.suspendedUntil &&
                    el('small', { className: 'bad', textContent: suspendedText(u.suspendedUntil) }),
            ),
            u.canManage
                ? el(
                    'div',
                    { className: 'actions' },
                    role,
                    suspendButton(u),
                    btn('Mot de passe', () =>
                        formDialog(
                              `Nouveau mot de passe de ${u.name}`,
                              [
                                  [
                                      'password',
                                      'Mot de passe (10 caractères au moins)',
                                      {
                                          type: 'password',
                                          minLength: 10,
                                          required: true,
                                          autocomplete: 'new-password',
                                      },
                                  ],
                              ],
                              'Remplacer',
                              act('Mot de passe remplacé. Ses appareils sont déconnectés.', (v) =>
                                  api(`/admin/users/${u.id}/password`, 'PUT', v),
                              ),
                        ),
                    ),
                    btn(
                        'Supprimer',
                        act(
                            'Compte supprimé.',
                            () => api('/admin/users/' + u.id, 'DELETE'),
                              `Supprimer définitivement le compte de ${u.name}, avec son profil et ses captures ?`,
                        ),
                    ),
                )
                : el('span', {
                    className: 'muted',
                    textContent: roleName(u) + (u.id === me.id ? ' (vous)' : ''),
                }),
        );
    }

    const q = el('input', { type: 'search', oninput: () => show() });

    function show()
    {
        const text = q.value.trim().toLowerCase();
        const found = a.users.filter((u) => (u.name + ' ' + u.login).toLowerCase().includes(text));

        list.replaceChildren(
            ...(found.length
                ? found.map(row)
                : [el('p', { className: 'empty', textContent: 'Aucun compte ne correspond.' })]),
        );
    }

    show();
    return [
        el(
            'div',
            { className: 'stats' },
            stat(a.users.length, 'compte', 'comptes'),
            stat(
                count((u) => u.online),
                'en ligne',
                'en ligne',
            ),
            stat(
                count((u) => u.role !== 'member'),
                "membre de l'équipe",
                "membres de l'équipe",
            ),
            stat(
                count((u) => u.suspendedUntil),
                'suspendu',
                'suspendus',
            ),
        ),
        el(
            'div',
            { className: 'filters' },
            el('label', { className: 'q' }, 'Rechercher un compte', q),
            btn(
                'Nouveau compte',
                () =>
                    formDialog(
                        'Nouveau compte',
                        [
                            ['user', 'Identifiant', { required: true, maxLength: 30, autocomplete: 'off' }],
                            ['name', 'Nom affiché', { maxLength: 30 }],
                            [
                                'password',
                                'Mot de passe (10 caractères au moins)',
                                {
                                    type: 'password',
                                    minLength: 10,
                                    required: true,
                                    autocomplete: 'new-password',
                                },
                            ],
                            ['role', 'Rôle', given.toReversed().map((r) => [r.id, r.name])],
                        ],
                        'Créer le compte',
                        act('Compte créé.', (v) => api('/admin/users', 'POST', v)),
                    ),
                true,
            ),
        ),
        list,
    ];
}

async function adminAccess()
{
    let a = await api('/admin');
    const code = el('div', { className: 'code', textContent: a.invite });

    const save = guard(async () =>
    {
        try
        {
            await api('/admin', 'PUT', { allowGuests: a.allowGuests, guestsCanInstall: a.guestsCanInstall });
            info = await api('/info');
            toast('Réglage enregistré.');
        }
        catch (e)
        {
            await route(true);
            throw e;
        }
    });

    const guests = [
        check('Accepter les invités sans compte', a.allowGuests, (e) =>
        {
            a.allowGuests = e.target.checked;
            save();
        }),
        check('Autoriser les invités à installer des jeux', a.guestsCanInstall, (e) =>
        {
            a.guestsCanInstall = e.target.checked;
            save();
        }),
    ];

    if (!a.canEditSettings)
    {
        guests.forEach((g) => (g.firstElementChild.disabled = true));
    }

    return [
        el(
            'div',
            { className: 'form' },
            el(
                'div',
                { className: 'panel' },
                el('h2', { textContent: "Code d'invitation" }),
                el('div', {
                    className: 'muted',
                    textContent:
                        "Sans ce code, personne ne peut créer de compte soi-même : c'est ce qui empêche un inconnu de s'inscrire sur votre serveur. Envoyez-le à vos amis ; ils le saisissent une seule fois, dans le launcher, en choisissant « Créer un compte ».",
                }),
                el('div', {
                    className: 'muted',
                    textContent:
                        "Ensuite, on se connecte avec son identifiant et son mot de passe. Vous pouvez aussi créer vous-même le compte de quelqu'un, sans code, dans la page Comptes.",
                }),
                code,
                el(
                    'div',
                    { className: 'actions' },
                    btn(
                        'Changer le code',
                        guard(async () =>
                        {
                            a = await api('/admin/invite', 'POST');
                            code.textContent = a.invite;
                            toast('Code changé.');
                        }),
                    ),
                ),
                el('div', {
                    className: 'muted',
                    textContent:
                        "Changez-le s'il a trop circulé : l'ancien cesse de fonctionner, et les comptes déjà créés ne changent pas.",
                }),
            ),
            el(
                'div',
                { className: 'panel' },
                el('h2', { textContent: 'Invités' }),
                el('div', {
                    className: 'muted',
                    textContent: "Un invité entre sans compte et sans code, mais n'a pas de profil.",
                }),
                guests,
                !a.canEditSettings &&
                    el('div', {
                        className: 'muted',
                        textContent: 'Seul un fondateur peut modifier ces réglages.',
                    }),
            ),
        ),
    ];
}

async function adminLog()
{
    const log = await api('/admin/log');
    return [
        log.length
            ? el(
                'ul',
                { className: 'log' },
                log.map((x) =>
                    el(
                        'li',
                        {},
                        el('span', {}, el('strong', { textContent: x.actor }), ' ' + x.text),
                        el('span', { className: 'muted', textContent: when(x.date) }),
                    ),
                ),
            )
            : el('p', {
                className: 'empty',
                textContent:
                    "Les actions de l'équipe (rôles, suspensions, contenus retirés) s'afficheront ici.",
            }),
    ];
}
