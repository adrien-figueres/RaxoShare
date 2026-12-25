'use strict';
const COLORS = ['#c9300f', '#a3216b', '#6b3fa0', '#2f55b5', '#0f6d7c', '#1d6b45', '#8a5a00', '#4a5560'];

let info;
let me;
let catalog;
let community;
let devices = [];
let timer;
let pageKey = '';

let target = localStorage.getItem('raxo-target') || '';
const filter = { q: '', platform: '' };

const gameById = (id) => catalog.games.find((g) => g.id === id);
const device = () => devices.find((d) => d.id === target);
const isActive = (j) => j.state === 'queued' || j.state === 'running';
const has = (d, id) => !!d?.state?.installed.includes(id);
const jobOf = (d, id) => d?.state?.jobs.find((j) => j.gameId === id && isActive(j));

// ---------- connexion ----------
function signedOut()
{
    clearTimeout(timer);
    $('shell').hidden = true;
    $('auth').hidden = false;

    if ($('sheet').open)
    {
        $('sheet').close();
    }

    if (info.needsSetup)
    {
        authForm('setup');
    }
    else
    {
        authHome();
    }
}

const authShow = (title, ...kids) =>
    $('auth').replaceChildren(
        el(
            'div',
            { className: 'volants', ariaHidden: 'true' },
            decor('m1'),
            decor('m2', 'switch'),
            decor('m3', 'ds'),
            decor('m4', 'psp'),
        ),
        el(
            'div',
            { className: 'auth-card' },
            el('a', { className: 'logo', href: '/' }, 'Raxo', el('b', { textContent: 'Share' })),
            el('h1', { textContent: title }),
            ...kids,
        ),
    );

function authHome()
{
    authShow(
        'Qui joue ?',
        el(
            'div',
            { className: 'alt' },
            btn('Se connecter', () => authForm('login'), true),
            btn('Créer un compte', () => authForm('register')),
            info.allowGuests &&
                btn(
                    'Continuer en invité',
                    guard(async () =>
                    {
                        await api('/guest', 'POST', {});
                        await start();
                    }),
                ),
        ),
        info.allowGuests &&
            el('p', {
                className: 'muted',
                textContent: 'Un invité parcourt le Store et voit qui est en ligne, sans profil.',
            }),
    );
}

function authForm(kind)
{
    const input = (type, autocomplete) => el('input', { type, autocomplete, required: true });

    const code = input('text', 'off');
    const name = el('input', { maxLength: 30, autocomplete: 'nickname' });
    const user = input('text', 'username');
    const password = input('password', kind === 'login' ? 'current-password' : 'new-password');

    const error = el('div', { className: 'error' });
    const text = { setup: 'Créer votre compte', register: 'Créer un compte', login: 'Se connecter' }[kind];

    error.setAttribute('role', 'alert');

    const go = el('button', {
        className: 'btn main',
        textContent: kind === 'login' ? 'Se connecter' : 'Créer le compte',
    });

    const form = el(
        'form',
        {},
        kind !== 'login' && field(kind === 'setup' ? "Code d'installation" : "Code d'invitation", code),
        kind === 'register' && field('Nom affiché', name),
        field('Identifiant', user),
        field(kind === 'login' ? 'Mot de passe' : 'Mot de passe (10 caractères au moins)', password),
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
            if (kind === 'register')
            {
                await api('/register', 'POST', { invite: code.value, name: name.value, ...login });
            }
            else
            {
                if (kind === 'setup')
                {
                    await api('/setup', 'POST', { code: code.value, ...login });
                    info.needsSetup = false;
                }

                await api('/login', 'POST', login);
            }

            await start();
        }
        catch (e)
        {
            error.textContent = e.message;
            go.disabled = false;
        }
    };

    const help = {
        setup: "Le code d'installation s'affiche sur le PC serveur : menu Démarrer, « Serveur RaxoShare ». Avec Docker, il est dans les journaux du conteneur RaxoShare.",
        register: 'Demandez-le à un fondateur ou à un administrateur : il est dans leur backoffice.',
    }[kind];

    authShow(
        text,
        help && el('p', { textContent: help }),
        form,
        kind !== 'setup' && el('div', { className: 'alt' }, btn('Retour', authHome)),
    );

    form.querySelector('input').focus();
}

// ---------- éléments communs ----------
const status = (g) =>
{
    const d = device();
    const j = jobOf(d, g.id);

    if (j)
    {
        return [j.total ? `${Math.floor((j.done / j.total) * 100)} % copié` : 'En attente', true];
    }

    return has(d, g.id) ? ['Installé', true] : [size(g.size), false];
};

const section = (title, ...kids) => el('section', {}, title && el('h2', { textContent: title }), ...kids);

const doing = (p) =>
{
    if (p.playing)
    {
        return `Joue à ${p.playing}`;
    }

    return p.launcher ? 'Dans le launcher' : 'Sur le site';
};

function person(p, id, note, on)
{
    const kids = [
        face(p.name, p.color, p.avatar, 52, p.guest),
        el(
            'div',
            {},
            el('strong', { textContent: p.name }),
            el('small', { textContent: note, className: on ? 'on' : '' }),
        ),
    ];

    const g = p.playing && catalog.games.find((x) => x.title === p.playing);

    if (g)
    {
        kids.unshift(backdrop(g));
        kids.push(box(g));
    }

    const className = 'person' + (g ? ' playing' : '');
    return id ? el('a', { className, href: '#/user/' + id }, ...kids) : el('div', { className }, ...kids);
}

const installed = () => catalog.games.filter((g) => has(device(), g.id));

// ---------- accueil et bibliothèque ----------
const byDate = () => [...catalog.games].sort((a, b) => (b.added || '').localeCompare(a.added || ''));
const popular = () => community.games.map((s) => [gameById(s.gameId), s]).filter((x) => x[0]);

/** Jeux à la une : le dernier joué, puis les plus joués et les nouveautés, de préférence avec un vrai fond. */
function featured(history)
{
    const list = [];

    const add = (g, kick) =>
    {
        if (g && list.length < 6 && !list.some((x) => x.g === g))
        {
            list.push({ g, kick });
        }
    };

    add(history[0], 'Votre dernier jeu');

    popular()
        .filter(([g]) => isWide(g))
        .slice(0, 2)
        .forEach(([g]) => add(g, 'Populaire sur ce serveur'));

    installed()
        .filter(isWide)
        .slice(0, 1)
        .forEach((g) => add(g, `Prêt sur ${device().name}`));

    byDate()
        .filter(isWide)
        .forEach((g) => add(g, 'Nouveau dans le Store'));

    byDate()
        .filter((g) => g.hasCover)
        .forEach((g) => add(g, 'À découvrir'));

    return list;
}

function quickActions(g)
{
    const d = device();
    const open = el('a', { className: 'btn', href: '#/game/' + g.id, textContent: 'Voir la fiche' });

    if (!d || !me.canInstall || jobOf(d, g.id))
    {
        return [open];
    }

    if (has(d, g.id))
    {
        return [
            d.online &&
                btn(`Lancer sur ${d.name}`, send('launch', g, `Lancement demandé sur ${d.name}.`), true),
            open,
        ];
    }

    return [
        btn(
            `Installer sur ${d.name}`,
            send(
                'install',
                g,
                d.online
                    ? 'Installation demandée.'
                    : `${d.name} est hors ligne : l'installation commencera à sa prochaine connexion.`,
            ),
            true,
        ),
        open,
    ];
}

async function homePage()
{
    const hour = new Date().getHours();
    const hello = hour >= 5 && hour < 18 ? 'Bonjour' : 'Bonsoir';
    const d = device();
    const mine = installed();

    let history;

    if (me.guest)
    {
        history = [];
    }
    else
    {
        history = [
            ...new Set((await api('/users/' + me.id)).history.map((h) => gameById(h.gameId)).filter(Boolean)),
        ];
    }

    const slides = featured(history).map((x) => ({ ...x, actions: quickActions(x.g) }));
    const text = me.guest ? hello : `${hello} ${me.name}`;

    const others = community.online.filter((p) => (me.guest ? p.name !== me.name : p.userId !== me.id));

    if (!slides.length)
    {
        ambiance();
    }

    return [
        slides.length ? stage(text, slides) : el('h1', { textContent: text }),
        history.length > 1 &&
            shelf(
                'Reprendre',
                history.slice(0, 10).map((g) => wide(g)),
                null,
                'wides',
            ),
        mine.length > 0 &&
            shelf(
                `Sur ${d.name}`,
                mine.map((g) => tile(g)),
                el('a', { className: 'more', href: '#/library', textContent: 'Tout voir' }),
            ),
        shelf(
            'Derniers ajouts',
            byDate()
                .slice(0, 14)
                .map((g) => tile(g)),
            el('a', { className: 'more', href: '#/store', textContent: 'Ouvrir le Store' }),
        ),
        section(
            'En ligne maintenant',
            others.length
                ? el(
                    'div',
                    { className: 'people' },
                    others.slice(0, 8).map((p) => person(p, p.userId, doing(p), true)),
                )
                : el('p', { className: 'muted', textContent: "Personne d'autre n'est en ligne." }),
        ),
    ];
}

const targetSelect = (id) =>
{
    const t = el(
        'select',
        {
            id,
            onchange: () =>
            {
                target = t.value;
                localStorage.setItem('raxo-target', target);
                refreshStatus();
                route();
            },
        },
        devices.length
            ? devices.map((d) =>
                el('option', { value: d.id, textContent: d.name + (d.online ? '' : ' (hors ligne)') }),
            )
            : el('option', { value: '', textContent: 'Aucune machine' }),
    );

    t.value = target;
    return t;
};

function libraryPage()
{
    const list = installed();
    const platforms = [...new Set(list.map((g) => g.platform))];
    return [
        el('h1', { textContent: 'Bibliothèque' }),
        devices.length > 1 && el('div', { className: 'filters' }, field('Machine', targetSelect('target'))),
        ...platforms.map((p) =>
            section(
                p,
                fit(
                    el(
                        'div',
                        { className: 'games' },
                        list.filter((g) => g.platform === p).map((g) => tile(g, size(g.size))),
                    ),
                ),
            ),
        ),
        !list.length &&
            el(
                'div',
                { className: 'empty' },
                el('p', {
                    textContent: device()
                        ? `Aucun jeu n'est installé sur ${device().name}.`
                        : 'Connectez le launcher Windows à votre compte : les jeux installés sur ce PC apparaîtront ici.',
                }),
                el(
                    'div',
                    { className: 'actions' },
                    el('a', { className: 'btn main', href: '#/store', textContent: 'Ouvrir le Store' }),
                    !device() &&
                        info.hasInstaller &&
                        el('a', {
                            className: 'btn',
                            href: '/download/launcher',
                            textContent: 'Télécharger le launcher Windows',
                        }),
                ),
            ),
    ];
}

// ---------- Store ----------
function storePage()
{
    const results = el('div', { className: 'vitrines' });
    const platforms = [...new Set(catalog.games.map((g) => g.platform))];

    const q = el('input', {
        type: 'search',
        placeholder: 'Rechercher un jeu',
        ariaLabel: 'Rechercher un jeu',
        value: filter.q,
        oninput: () =>
        {
            filter.q = q.value;
            show();
        },
    });

    const pick = (value) =>
    {
        filter.platform = value;
        show();
        scrollTo({ top: 0, behavior: calm.matches ? 'auto' : 'smooth' });
    };

    const chips = el('div', { className: 'chips' });

    const chip = (text, value) =>
    {
        const b = btn(text, () => pick(value), filter.platform === value);
        b.ariaPressed = String(filter.platform === value);
        return b;
    };

    function show()
    {
        const text = filter.q.trim().toLowerCase();
        chips.replaceChildren(chip('Tout', ''), ...platforms.map((x) => chip(x, x)));

        if (text || filter.platform)
        {
            ambiance();

            const list = catalog.games.filter(
                (g) =>
                    (!filter.platform || g.platform === filter.platform) &&
                    g.title.toLowerCase().includes(text),
            );

            results.replaceChildren(
                list.length
                    ? fit(
                        el(
                            'div',
                            { className: 'games' },
                            list.map((g) => tile(g)),
                        ),
                    )
                    : el('p', {
                        className: 'empty',
                        textContent: 'Aucun jeu ne correspond à cette recherche.',
                    }),
            );

            return refreshStatus();
        }

        const front = byDate()
            .filter((g) => g.hasCover)
            .slice(0, 15);

        const best = popular().slice(0, 12);

        const scenes = byDate()
            .filter((g) => g.hasBackdrop)
            .slice(0, 14);

        const consoles = platforms.map((x) =>
            consoleCard(
                x,
                catalog.games.filter((g) => g.platform === x),
                () => pick(x),
            ),
        );

        results.replaceChildren(
            ...[
                front.length > 4 && deck(front, (g) => status(g)[0]),
                shelf('Par console', consoles, null, 'wides'),
                best.length &&
                    shelf(
                        'Les plus joués ici',
                        best.map(([g, s]) => tile(g, `${time(s.seconds)} de jeu`)),
                    ),
                scenes.length > 2 &&
                    shelf(
                        'En images',
                        scenes.map((g) => wide(g)),
                        null,
                        'wides',
                    ),
                ...platforms.map((x) =>
                    shelf(
                        x,
                        catalog.games
                            .filter((g) => g.platform === x)
                            .slice(0, 20)
                            .map((g) => tile(g)),
                        el('button', {
                            type: 'button',
                            className: 'more',
                            textContent: 'Tout voir',
                            onclick: () => pick(x),
                        }),
                    ),
                ),
            ].filter(Boolean),
        );
    }

    show();
    return [
        el(
            'header',
            { className: 'store-head' },
            el('h1', { textContent: 'Store' }),
            q,
            devices.length > 1 && targetSelect('target'),
        ),
        chips,
        results,
    ];
}

/** Met à jour les états sans recréer la page (garde le défilement et le focus). */
function refreshStatus()
{
    document.querySelectorAll('[data-game]').forEach((s) =>
    {
        const g = gameById(s.dataset.game);

        if (!g)
        {
            return;
        }

        const [text, on] = status(g);
        s.textContent = text;
        s.className = on ? 'on' : '';
    });

    const j = jobOf(device(), location.hash.split('/')[2]);

    if (j && $('copy'))
    {
        $('copy').textContent = j.step + (j.total ? `, ${size(j.done)} sur ${size(j.total)}` : '');
        $('copy-bar').value = j.total ? j.done / j.total : 0;
    }
}

const send = (kind, g, message) =>
    guard(async () =>
    {
        await api(`/devices/${target}/commands`, 'POST', { kind, gameId: g.id });
        toast(message);
        await poll();
    });

function gamePage(id)
{
    const g = gameById(id);

    if (!g)
    {
        return [el('p', { className: 'empty', textContent: "Ce jeu n'est plus disponible." })];
    }

    ambiance(g);

    const d = device();
    const job = jobOf(d, id);
    const emu = catalog.emulators.find((e) => e.id === g.emulatorId);
    const stat = community.games.find((s) => s.gameId === id);

    const actions = el('div', { className: 'actions' });

    if (d && me.canInstall)
    {
        if (job)
        {
            actions.append(btn('Annuler la copie', send('cancel', g, 'Annulation demandée.')));
        }
        else if (d.state?.playing === id)
        {
            actions.append(el('strong', { className: 'on', textContent: `Partie en cours sur ${d.name}.` }));
        }
        else if (has(d, id))
        {
            actions.append(
                btn(`Lancer sur ${d.name}`, send('launch', g, `Lancement demandé sur ${d.name}.`), true),
                btn(
                    'Désinstaller',
                    async () =>
                        (await ask(`Supprimer ${g.title} de ${d.name} ?`, 'Supprimer')) &&
                        send('uninstall', g, 'Désinstallation demandée.')(),
                ),
            );
        }
        else
        {
            actions.append(
                btn(
                    `Installer sur ${d.name}`,
                    send(
                        'install',
                        g,
                        d.online
                            ? 'Installation demandée.'
                            : `${d.name} est hors ligne : l'installation commencera à sa prochaine connexion.`,
                    ),
                    true,
                ),
            );
        }
    }

    if (me.canInstall)
    {
        actions.append(
            el('a', {
                className: 'btn',
                href: `/api/games/${id}/zip?emulator=true`,
                textContent: 'Télécharger en zip',
            }),
        );
    }
    else
    {
        actions.append(btn("Créer un compte pour l'installer", logout, true));
    }

    const progress =
        job &&
        el(
            'div',
            { className: 'suivi' },
            el('span', { id: 'copy' }),
            el('progress', { id: 'copy-bar', max: 1, value: 0, ariaLabel: 'Avancement' }),
        );

    const fact = (label, value) =>
        value && el('div', {}, el('dt', { textContent: label }), el('dd', { textContent: value }));

    const near = catalog.games
        .filter((x) => x !== g && x.platform === g.platform)
        .map((x) => [x, !!g.genre && x.genre === g.genre])
        .sort((a, b) => b[1] - a[1])
        .slice(0, 14)
        .map((x) => x[0]);

    return [
        el('div', { className: 'scene' }, backdrop(g, false)),
        el('button', {
            type: 'button',
            className: 'btn retour',
            textContent: 'Retour',
            onclick: () => (history.length > 1 ? history.back() : (location.hash = '#/store')),
        }),
        el(
            'div',
            { className: 'fiche' },
            turntable(g),
            el(
                'div',
                {},
                heading('h1', g),
                el('p', { className: 'facts', textContent: facts(g) }),
                devices.length > 1 && me.canInstall && field('Machine', targetSelect('target')),
                actions,
                progress,
                me.canInstall &&
                    !d &&
                    el('p', {
                        className: 'suivi muted',
                        textContent:
                            'Connectez le launcher Windows à votre compte pour installer des jeux à distance.',
                    }),
            ),
        ),
        g.shots > 0 && gallery(g),
        el(
            'div',
            { className: 'about' },
            g.notes &&
                section(
                    'Présentation',
                    el('p', { className: 'bio', textContent: g.notes.replace(/\s*\n\s*\n\s*/g, '\n\n') }),
                ),
            el(
                'dl',
                { className: 'panel' },
                fact('Développeur', g.developer),
                fact('Genre', g.genre?.replaceAll(';', ',')),
                fact('Année', g.year),
                fact('Taille', size(g.size)),
                fact('Émulateur', emu?.title),
                fact(
                    'Joué ici',
                    stat && `${plural(stat.players, 'membre', 'membres')}, ${time(stat.seconds)}`,
                ),
            ),
        ),
        near.length > 0 &&
            shelf(
                `Aussi sur ${g.platform}`,
                near.map((x) => tile(x)),
            ),
    ];
}

$('sheet').onclick = (e) =>
{
    $('sheet').close();
};

// ---------- communauté et profils ----------
function communityPage()
{
    return [
        el('h1', { textContent: 'Communauté' }),
        section(
            'En ligne',
            community.online.length
                ? el(
                    'div',
                    { className: 'people' },
                    community.online.map((p) => person(p, p.userId, doing(p), true)),
                )
                : el('p', { className: 'empty', textContent: "Personne n'est visible en ligne." }),
        ),
        section(
            'Membres',
            el(
                'div',
                { className: 'people' },
                community.members.map((m) =>
                {
                    let activite;

                    if (m.seconds)
                    {
                        activite = `${time(m.seconds)} de jeu`;
                    }
                    else if (m.online)
                    {
                        activite = 'En ligne';
                    }
                    else
                    {
                        activite = 'Hors ligne';
                    }

                    return person(m, m.id, [m.badge?.name || staff(m.role), activite].filter(Boolean).join(', '));
                }),
            ),
        ),
    ];
}

const medals = (list) =>
    el(
        'div',
        { className: 'medals' },
        list.map((a) =>
            el(
                'div',
                { className: a.unlocked ? '' : 'locked' },
                el(
                    'span',
                    { className: 'piece' },
                    icon('M12 2.4l2.9 6 6.6.9-4.8 4.6 1.2 6.6L12 17.3l-5.9 3.2 1.2-6.6L2.5 9.3l6.6-.9z'),
                ),
                el(
                    'div',
                    {},
                    el('strong', { textContent: a.name }),
                    el('small', { textContent: a.description }),
                    el('small', {
                        textContent: a.unlocked ? 'Obtenu ' + when(a.unlocked) : 'Pas encore obtenu',
                    }),
                ),
            ),
        ),
    );

function shots(list, mine, moderated)
{
    return el(
        'div',
        { className: 'shots' },
        list.map((c) =>
            el(
                'div',
                {},
                el(
                    'button',
                    {
                        className: 'shot',
                        onclick: () =>
                            lightbox(
                                list.map((x) => ({
                                    src: '/api/media/' + x.media,
                                    alt: x.caption || x.gameTitle || 'Capture',
                                })),
                                list.indexOf(c),
                            ),
                    },
                    el('img', {
                        src: '/api/media/' + c.media,
                        alt: c.caption || c.gameTitle || 'Capture',
                        loading: 'lazy',
                    }),
                    el('small', { className: 'muted', textContent: c.caption || c.gameTitle || '' }),
                ),
                mine &&
                    btn(
                        'Supprimer',
                        guard(async () =>
                        {
                            if (await ask('Supprimer cette capture de votre profil ?', 'Supprimer'))
                            {
                                await api('/me/captures/' + c.media, 'DELETE');
                                await route(true);
                            }
                        }),
                    ),
                moderated &&
                    btn(
                        'Retirer',
                        act(
                            'Capture retirée.',
                            () => api(`/users/${moderated}/captures/${c.media}`, 'DELETE'),
                            'Retirer cette capture du profil ?',
                        ),
                    ),
            ),
        ),
    );
}

async function profilePage(id)
{
    const p = await api('/users/' + encodeURIComponent(id));
    const played = (g) => p.games.find((x) => x.gameId === g.id);
    const top = p.games.map((x) => gameById(x.gameId)).find((g) => g && isWide(g)); // sans bannière, le jeu préféré sert de décor

    const banner = el(
        'div',
        { className: 'banner' },
        p.banner ? el('img', { src: '/api/media/' + p.banner, alt: '' }) : top && backdrop(top, false),
    );

    banner.style.background = p.color;

    const showcase = (s) =>
    {
        const body = {
            text: () => s.text && el('div', { className: 'bio', textContent: s.text }),
            games: () =>
            {
                const l = s.items.map(gameById).filter(Boolean);
                return (
                    l.length &&
                    fit(
                        el(
                            'div',
                            { className: 'games' },
                            l.map((g) => tile(g, played(g) ? time(played(g).seconds) : g.platform)),
                        ),
                    )
                );
            },
            captures: () =>
            {
                const l = p.captures.filter((c) => s.items.includes(c.media));
                return l.length && shots(l);
            },
            achievements: () =>
            {
                const l = p.achievements.filter((a) => a.unlocked && s.items.includes(a.id));
                return l.length && medals(l);
            },
        }[s.kind]();

        if (body)
        {
            return el('section', { className: 'panel' }, s.title && el('h2', { textContent: s.title }), body);
        }

        return null;
    };

    const stat = (v, l) => el('div', {}, el('strong', { textContent: v }), l);
    let activite;

    if (p.playing)
    {
        activite = `Joue à ${p.playing}`;
    }
    else if (p.online)
    {
        activite = 'En ligne';
    }
    else
    {
        activite = 'Hors ligne';
    }

    return [
        el(
            'div',
            {},
            banner,
            el(
                'div',
                { className: 'idcard' },
                face(p.name, p.color, p.avatar, 124),
                el(
                    'div',
                    {},
                    el('h1', { textContent: p.name }),
                    p.badge
                        ? insigne(p.badge)
                        : staff(p.role) && el('span', { className: 'role', textContent: staff(p.role) }),
                    el('span', {
                        className: p.online ? 'on' : 'muted',
                        textContent: activite,
                    }),
                ),
                p.mine && el('a', { className: 'btn', href: '#/edit', textContent: 'Modifier mon profil' }),
            ),
        ),
        p.canModerate && moderationPanel(p),
        p.bio && el('p', { className: 'bio', textContent: p.bio }),
        p.activityHidden
            ? el('p', { className: 'muted', textContent: `${p.name} garde son activité privée.` })
            : el(
                'div',
                { className: 'stats' },
                stat(p.seconds ? time(p.seconds) : '0 h', 'de jeu'),
                stat(p.games.length, p.games.length < 2 ? 'jeu essayé' : 'jeux essayés'),
                stat(
                      `${p.achievements.filter((a) => a.unlocked).length} sur ${p.achievements.length}`,
                      'succès',
                ),
                stat(p.captures.length, p.captures.length < 2 ? 'capture' : 'captures'),
            ),
        ...p.showcases.map(showcase),
        p.games.length > 0 &&
            shelf(
                'Jeux les plus joués',
                p.games.slice(0, 12).map((x) =>
                {
                    if (gameById(x.gameId))
                    {
                        return tile(gameById(x.gameId), time(x.seconds));
                    }

                    return el(
                        'div',
                        { className: 'game' },
                        el('span', { className: 'rayon' }, box(null, x.title)),
                        el('strong', { textContent: x.title }),
                        el('small', { textContent: time(x.seconds) }),
                    );
                }),
            ),
        p.history.length > 0 && section('Historique', journal(p.history.slice(0, 18))),
        (p.mine || p.captures.length > 0) &&
            section(
                'Captures',
                p.captures.length > 0 && shots(p.captures, p.mine, p.canModerate && p.id),
                p.mine &&
                    el(
                        'div',
                        { className: 'actions' },
                        btn(
                            'Ajouter une image',
                            guard(async () =>
                            {
                                await api('/me/captures', 'POST', await pickImage(2560, 1440, false));
                                await route(true);
                            }),
                        ),
                    ),
            ),
        p.achievements.length > 0 && section('Succès', medals(p.achievements)),
    ];
}

async function editPage()
{
    if (me.guest)
    {
        return guestPage();
    }

    const p = await api('/users/' + me.id);

    const name = el('input', { value: p.name, maxLength: 30, required: true });
    const bio = el('textarea', { value: p.bio, maxLength: 500 });

    let color = p.color;
    let visible = p.visible;
    let activity = p.showActivity;

    const list = p.showcases.map((s) => ({ ...s, items: [...s.items] }));
    const panels = el('div', { className: 'form' });

    const image = (label, path, w, h) =>
        btn(
            label,
            guard(async () =>
            {
                await api(path, 'PUT', await pickImage(w, h, true));
                toast('Image mise à jour.');
                me = await api('/me');
                renderMe();
            }),
        );

    function choices(s)
    {
        if (s.kind === 'text')
        {
            return field(
                'Texte',
                el('textarea', {
                    value: s.text || '',
                    maxLength: 1000,
                    oninput: (e) => (s.text = e.target.value),
                }),
            );
        }

        const all = {
            games: () =>
                catalog.games
                    .map((g) => [g.id, [box(g), g.title]])
                    .sort((a, b) => s.items.includes(b[0]) - s.items.includes(a[0])),
            captures: () =>
                p.captures.map((c) => [
                    c.media,
                    [
                        el('img', {
                            src: '/api/media/' + c.media,
                            alt: c.gameTitle || 'Capture',
                            loading: 'lazy',
                        }),
                    ],
                ]),
            achievements: () => p.achievements.filter((a) => a.unlocked).map((a) => [a.id, [a.name]]),
        }[s.kind]();

        if (!all.length)
        {
            return el('p', {
                className: 'muted',
                textContent:
                    s.kind === 'captures'
                        ? 'Publiez une capture pour pouvoir la choisir ici.'
                        : 'Obtenez un succès pour pouvoir le choisir ici.',
            });
        }

        return el(
            'div',
            { className: 'picks' },
            all.map(([id, kids]) =>
            {
                const b = el(
                    'button',
                    {
                        type: 'button',
                        ariaPressed: String(s.items.includes(id)),
                        onclick: () =>
                        {
                            if (s.items.includes(id))
                            {
                                s.items = s.items.filter((x) => x !== id);
                            }
                            else if (s.items.length < 8)
                            {
                                s.items.push(id);
                            }
                            else
                            {
                                return toast('8 éléments au maximum par vitrine.');
                            }

                            b.ariaPressed = String(s.items.includes(id));
                        },
                    },
                    ...kids,
                );

                return b;
            }),
        );
    }

    function show()
    {
        panels.replaceChildren(
            ...list.map((s, i) =>
                el(
                    'div',
                    { className: 'panel' },
                    field(
                        'Titre',
                        el('input', {
                            value: s.title,
                            maxLength: 60,
                            oninput: (e) => (s.title = e.target.value),
                        }),
                    ),
                    choices(s),
                    el(
                        'div',
                        { className: 'actions' },
                        i > 0 &&
                            btn('Monter', () =>
                            {
                                list.splice(i - 1, 0, list.splice(i, 1)[0]);
                                show();
                            }),
                        btn('Retirer', () =>
                        {
                            list.splice(i, 1);
                            show();
                        }),
                    ),
                ),
            ),
        );
    }

    const add = (text, kind) =>
        btn('Ajouter : ' + text.toLowerCase(), () =>
        {
            if (list.length >= 8)
            {
                return toast('Un profil peut avoir 8 vitrines au maximum.');
            }

            list.push({ kind, title: kind === 'text' ? '' : text, items: [], text: '' });
            show();
        });

    show();

    const form = el(
        'form',
        { className: 'form' },
        el(
            'div',
            { className: 'panel' },
            field('Nom affiché', name),
            field('Présentation', bio),
            el(
                'div',
                { className: 'swatches' },
                COLORS.map((c) =>
                {
                    const s = el('span');
                    s.style.background = c;
                    return el(
                        'label',
                        {},
                        el('input', {
                            type: 'radio',
                            name: 'color',
                            checked: c === color,
                            ariaLabel: 'Couleur ' + c,
                            onchange: () => (color = c),
                        }),
                        s,
                    );
                }),
            ),
            el(
                'div',
                { className: 'actions' },
                image('Changer la photo', '/me/avatar', 512, 512),
                image('Changer la bannière', '/me/banner', 1500, 400),
            ),
        ),
        el(
            'div',
            { className: 'panel' },
            el('h2', { textContent: 'Confidentialité' }),
            check('Me montrer en ligne', visible, (e) => (visible = e.target.checked)),
            check(
                'Montrer mes heures, mon historique et mes succès',
                activity,
                (e) => (activity = e.target.checked),
            ),
        ),
        el(
            'div',
            {},
            el('h2', { textContent: 'Vitrines' }),
            el('p', {
                className: 'muted',
                textContent: "Elles s'affichent en haut de votre profil, dans cet ordre.",
            }),
            panels,
        ),
        el(
            'div',
            { className: 'actions' },
            add('Jeux favoris', 'games'),
            add('Captures', 'captures'),
            add('Succès', 'achievements'),
            add('Texte libre', 'text'),
        ),
        el(
            'div',
            { className: 'actions' },
            el('button', { className: 'btn main', textContent: 'Enregistrer' }),
            el('a', { className: 'btn', href: '#/me', textContent: 'Annuler' }),
        ),
    );

    form.onsubmit = guard(async (ev) =>
    {
        ev.preventDefault();

        await api('/me/profile', 'PUT', {
            name: name.value,
            bio: bio.value,
            color,
            visible,
            showActivity: activity,
            showcases: list,
        });

        me = await api('/me');
        renderMe();
        location.hash = '#/me';
    });

    return [el('h1', { textContent: 'Modifier mon profil' }), form];
}

const guestPage = () => [
    el('h1', { textContent: 'Vous êtes invité' }),
    el('p', {
        className: 'empty',
        textContent: 'Avec un compte, vos heures, succès et captures sont gardés sur votre profil.',
    }),
    el('div', { className: 'actions' }, btn('Créer un compte ou se connecter', logout, true)),
];

async function capturesPage()
{
    if (me.guest)
    {
        return guestPage();
    }

    const p = await api('/users/' + me.id);
    return [
        el('h1', { textContent: 'Captures' }),
        el('p', {
            className: 'muted',
            textContent:
                'Dans le launcher Windows, Ctrl+F12 prend une capture pendant une partie. Celles que vous publiez apparaissent ici et sur votre profil.',
        }),
        el(
            'div',
            { className: 'actions' },
            btn(
                'Ajouter une image',
                guard(async () =>
                {
                    await api('/me/captures', 'POST', await pickImage(2560, 1440, false));
                    await route(true);
                }),
                true,
            ),
        ),
        p.captures.length
            ? shots(p.captures, true)
            : el('p', { className: 'empty', textContent: "Aucune capture pour l'instant." }),
    ];
}

// ---------- machines ----------
const KIND = { install: 'Installation', uninstall: 'Désinstallation' };

function devicesPage()
{
    const list = devices.map((d) =>
    {
        const jobs = (d.state?.jobs || []).map((j) =>
            el(
                'div',
                { className: 'job' },
                el(
                    'div',
                    {},
                    el('strong', { textContent: j.title }),
                    el('br'),
                    el('small', {
                        className: j.state === 'failed' ? 'bad' : '',
                        textContent:
                            j.error ||
                            `${KIND[j.kind]} : ${j.step.toLowerCase()}${j.state === 'running' && j.total ? `, ${size(j.done)} sur ${size(j.total)}` : ''}`,
                    }),
                ),
                isActive(j)
                    ? btn(
                        'Annuler',
                        guard(async () =>
                        {
                            await api(`/devices/${d.id}/commands`, 'POST', {
                                kind: 'cancel',
                                gameId: j.gameId,
                            });

                            toast('Annulation demandée.');
                        }),
                    )
                    : el('span'),
                isActive(j) && el('progress', { max: j.total || 1, value: j.done, ariaLabel: j.title }),
            ),
        );

        const facts = [
            d.state && plural(d.state.installed.length, 'jeu installé', 'jeux installés'),
            d.state && `${size(d.state.freeBytes)} libres`,
            d.pending && plural(d.pending, 'commande en attente', 'commandes en attente'),
        ]
            .filter(Boolean)
            .join(', ');

        return el(
            'article',
            { className: 'device' },
            el(
                'header',
                {},
                el('h3', { textContent: d.name }),
                el('span', {
                    className: 'state' + (d.online ? ' on' : ''),
                    textContent: d.online ? 'En ligne' : 'Hors ligne',
                }),
                btn(
                    'Révoquer',
                    guard(async () =>
                    {
                        if (
                            await ask(
                                `Révoquer ${d.name} ? Cette machine devra se reconnecter. Ses jeux installés restent en place.`,
                                'Révoquer',
                            )
                        )
                        {
                            await api('/devices/' + d.id, 'DELETE');
                            await poll();
                        }
                    }),
                ),
            ),
            el('div', { className: 'state', textContent: facts }),
            jobs,
        );
    });

    if (!list.length)
    {
        list.push(
            el(
                'div',
                { className: 'empty' },
                el('p', {
                    textContent:
                        'Installez le launcher Windows sur un PC et connectez-le avec votre compte. Il apparaîtra ici.',
                }),
                info.hasInstaller &&
                    el('a', {
                        className: 'btn main',
                        href: '/download/launcher',
                        textContent: 'Télécharger le launcher Windows',
                    }),
            ),
        );
    }

    return [el('h1', { textContent: 'Machines' }), ...list];
}

// ---------- réglages ----------
const logout = guard(async () =>
{
    await api('/logout', 'POST');
    signedOut();
});

/**
 * Vrai si la version proposée est plus récente. Les nombres sont comparés un par un, jamais le texte : la première
 * release s'annonce « 01.000.01 », avec un zéro de plus que « 1.000.01 ».
 */
function isNewerVersion(proposee, installee)
{
    const nombresProposes = proposee.split('.').map(Number);
    const nombresInstalles = installee.split('.').map(Number);

    for (let position = 0; position < nombresProposes.length; position++)
    {
        const nombrePropose = nombresProposes[position];
        const nombreInstalle = nombresInstalles[position] || 0;

        if (nombrePropose !== nombreInstalle)
        {
            return nombrePropose > nombreInstalle;
        }
    }

    return false;
}

/** Vrai si le serveur propose une app plus récente. */
function appOutdated()
{
    const app = navigator.userAgent.match(/RaxoShareAndroid(?:\/([\d.]+))?/);

    if (!app || !info.hasAndroid)
    {
        return false;
    }

    // Les premières apps ne donnaient pas leur version.
    return isNewerVersion(info.androidVersion, app[1] || '');
}

/** Versions de l'app installée et du backoffice, chacune avec son numéro. */
function versionsCard()
{
    const app = navigator.userAgent.match(/RaxoShareAndroid\/([\d.]+)/);
    let versionApp = 'inconnue';

    if (app)
    {
        versionApp = app[1];
    }

    return el(
        'div',
        { className: 'panel' },
        el('h2', { textContent: 'Versions' }),
        el('div', { className: 'muted', textContent: `App Android : ${versionApp}` }),
        el('div', { className: 'muted', textContent: `Backoffice : ${info.version}` }),
    );
}

const updateCard = () =>
    appOutdated() &&
    el(
        'div',
        { className: 'panel' },
        el('h2', { textContent: `App Android ${info.androidVersion} est disponible` }),
        el('p', { className: 'muted', textContent: "Android vous demandera d'accepter l'installation." }),
        el(
            'div',
            {},
            el('a', { className: 'btn main', href: '/download/android', textContent: "Mettre à jour l'app" }),
        ),
    );

async function settingsPage()
{
    if (me.guest)
    {
        return [updateCard(), ...guestPage(), versionsCard()];
    }

    const box = el('div', { className: 'form' });

    if (atLeast('admin'))
    {
        box.append(
            el(
                'div',
                { className: 'panel' },
                el('h2', { textContent: 'Serveur' }),
                el('div', {
                    className: 'muted',
                    textContent: "Comptes, rôles, code d'invitation et invités se gèrent dans le backoffice.",
                }),
                el(
                    'div',
                    {},
                    el('a', { className: 'btn', href: '#/admin', textContent: 'Ouvrir le backoffice' }),
                ),
            ),
        );
    }

    const old = el('input', { type: 'password', autocomplete: 'current-password', required: true });

    const next = el('input', {
        type: 'password',
        autocomplete: 'new-password',
        minLength: 10,
        required: true,
    });

    const form = el(
        'form',
        { className: 'panel' },
        el('h2', { textContent: 'Mot de passe' }),
        field('Mot de passe actuel', old),
        field('Nouveau mot de passe (10 caractères au moins)', next),
        el('div', {}, el('button', { className: 'btn', textContent: 'Changer le mot de passe' })),
    );

    form.onsubmit = guard(async (ev) =>
    {
        ev.preventDefault();
        await api('/me/password', 'POST', { current: old.value, new: next.value });
        form.reset();
        toast('Mot de passe changé.');
    });

    const sound = el(
        'div',
        { className: 'panel' },
        el('h2', { textContent: 'Affichage et son' }),
        check('Jouer la mélodie au démarrage', localStorage.getItem('raxo-sound') !== 'off', (e) =>
            localStorage.setItem('raxo-sound', e.target.checked ? 'on' : 'off'),
        ),
        document.fullscreenEnabled && el('div', {}, btn('Plein écran', fullscreen)),
    );

    box.prepend(sound);
    box.append(form, versionsCard(), el('div', {}, btn("Changer d'utilisateur", logout)));
    return [el('h1', { textContent: 'Réglages' }), updateCard(), box];
}

// ---------- navigation et actualisation ----------
const fullscreen = guard(() =>
    document.fullscreenElement ? document.exitFullscreen() : document.documentElement.requestFullscreen(),
);

const DOCK = [
    [
        'home',
        'Accueil',
        'M4 11.2 12 4l8 7.2V19a1.6 1.6 0 0 1-1.6 1.6H5.6A1.6 1.6 0 0 1 4 19zM9.6 20.4v-5.6h4.8v5.6',
    ],
    [
        'store',
        'Store',
        'M5.2 8.4h13.6l1 10.4a1.8 1.8 0 0 1-1.8 2H6a1.8 1.8 0 0 1-1.8-2zM8.4 11V7.4a3.6 3.6 0 0 1 7.2 0V11',
    ],
    ['library', 'Bibliothèque', 'M3.6 4.4h3.8v15.4H3.6zM7.4 7.4h4.2v12.4H7.4zM12.9 5.8l3.8-1 3.8 14-3.8 1z'],
    [
        'community',
        'Communauté',
        'M9 11a3.6 3.6 0 1 0 0-7.2A3.6 3.6 0 0 0 9 11zM2.6 20a6.4 6.4 0 0 1 12.8 0M16 4.2a3.4 3.4 0 0 1 0 6.4M18 14.4a6 6 0 0 1 3.4 5.6',
    ],
    [
        'captures',
        'Captures',
        'M4.6 7.4h2.8l1.7-2.6h5.8l1.7 2.6h2.8A1.6 1.6 0 0 1 21 9v9a1.6 1.6 0 0 1-1.6 1.6H4.6A1.6 1.6 0 0 1 3 18V9a1.6 1.6 0 0 1 1.6-1.6zM12 16.6a3.4 3.4 0 1 0 0-6.8 3.4 3.4 0 0 0 0 6.8z',
        true,
    ],
    [
        'devices',
        'Machines',
        'M4.2 4.4h15.6A1.4 1.4 0 0 1 21.2 6v9.4a1.4 1.4 0 0 1-1.4 1.4H4.2a1.4 1.4 0 0 1-1.4-1.4V6a1.4 1.4 0 0 1 1.4-1.6zM8.6 20.4h6.8',
        true,
    ],
    ['me', 'Profil'],
    [
        'settings',
        'Réglages',
        'M3.4 7h9.2M18.6 7h2M15.6 10a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM20.6 17h-9.2M5.4 17h-2M8.4 20a3 3 0 1 0 0-6 3 3 0 0 0 0 6z',
        true,
    ],
    [
        'admin',
        'Backoffice',
        'M12 2.8 19.6 5.6v5.6c0 4.8-3.2 8.2-7.6 10-4.4-1.8-7.6-5.2-7.6-10V5.6zM8.6 11.8l2.4 2.4 4.4-4.6',
        true,
        'admin',
    ],
];

const dockItems = () => DOCK.filter((x) => !x[4] || atLeast(x[4]));

function icon(d)
{
    const ns = 'http://www.w3.org/2000/svg';
    const s = document.createElementNS(ns, 'svg');
    const p = document.createElementNS(ns, 'path');

    s.setAttribute('viewBox', '0 0 24 24');
    s.setAttribute('aria-hidden', 'true');
    p.setAttribute('d', d);
    s.append(p);
    return s;
}

/** Dock, menu et couleur du bureau selon l'utilisateur. */
function renderMe()
{
    $('dock').replaceChildren(
        ...dockItems().map(([id, name, d, extra]) =>
            el(
                'a',
                { href: '#/' + id, className: extra ? 'extra' : '' },
                d ? icon(d) : face(me.name, me.color, me.avatar, 28, me.guest),
                el('span', { className: 'nom', textContent: name }),
            ),
        ),
    );

    const close = (f) => () =>
    {
        $('menu').open = false;
        f();
    };

    $('menu').lastElementChild.replaceChildren(
        ...dockItems()
            .filter((x) => x[3])
            .map(([id, name]) =>
                el('a', {
                    className: 'small',
                    href: '#/' + id,
                    textContent: name,
                    onclick: () => ($('menu').open = false),
                }),
            ),
        ...(document.fullscreenEnabled
            ? [el('button', { textContent: 'Plein écran', onclick: close(fullscreen) })]
            : []),
        el('button', { textContent: "Changer d'utilisateur", onclick: close(logout) }),
    );
}

document.addEventListener('click', (e) =>
{
    if (!$('menu').contains(e.target))
    {
        $('menu').open = false;
    }
});

document.addEventListener('keydown', (e) =>
{
    if (e.key === 'Escape')
    {
        $('menu').open = false;
    }
});

function renderStatus()
{
    $('clock').textContent = new Date().toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' });
    $('online').textContent = community ? `${community.online.length} en ligne` : '';
    let job;
    let playing;

    for (const d of devices)
    {
        job ||= d.state?.jobs.find((j) => j.state === 'running');

        if (d.online && d.state?.playing)
        {
            playing ||= gameById(d.state.playing)?.title;
        }
    }

    $('activity').hidden = !job && !playing;

    if (job)
    {
        $('activity').firstElementChild.textContent = job.title;
    }
    else
    {
        $('activity').firstElementChild.textContent = playing ? `Joue à ${playing}` : '';
    }

    $('activity').lastElementChild.hidden = !job;

    if (job)
    {
        $('activity').lastElementChild.value = job.total ? job.done / job.total : 0;
    }
}

setInterval(() =>
{
    if (!$('shell').hidden)
    {
        renderStatus();
    }
}, 5000);

/** Ce qui, en changeant, oblige à reconstruire la page affichée. */
function dataKey(name)
{
    if (name === 'community')
    {
        return JSON.stringify([community.online, community.members]);
    }

    if (name === 'devices')
    {
        return JSON.stringify(devices);
    }

    const d = device();

    if (name === 'home')
    {
        return JSON.stringify([target, d?.online, d?.state?.installed, community.online]);
    }

    if (name === 'library')
    {
        return JSON.stringify([target, d?.state?.installed, devices.map((x) => [x.id, x.online])]);
    }

    if (name === 'game')
    {
        const id = location.hash.split('/')[2];
        return JSON.stringify([
            target,
            has(d, id),
            !!jobOf(d, id),
            d?.state?.playing,
            devices.map((x) => [x.id, x.online]),
        ]);
    }

    if (name === 'store')
    {
        return JSON.stringify(devices.map((d) => [d.id, d.name, d.online]));
    }

    return '';
}

const PAGES = {
    home: homePage,
    library: libraryPage,
    captures: capturesPage,
    game: gamePage,
    store: storePage,
    community: communityPage,
    devices: devicesPage,
    settings: settingsPage,
    admin: adminPage,
    edit: editPage,
    me: () => (me.guest ? guestPage() : profilePage(me.id)),
    user: profilePage,
};

async function route(force)
{
    const [, name = 'home', arg] = location.hash.split('/');
    const page = Object.hasOwn(PAGES, name) ? name : 'home';

    const where = page + '/' + (arg || '');
    const key = where + dataKey(page);

    if (!force && key === pageKey)
    {
        return;
    }

    // Ne jamais reconstruire le Store pendant une saisie ou un choix dans une liste.
    if (
        !force &&
        pageKey.startsWith(where) &&
        page === 'store' &&
        $('main').contains(document.activeElement) &&
        /INPUT|SELECT/.test(document.activeElement.tagName)
    )
    {
        return;
    }

    const same = pageKey.startsWith(where);
    pageKey = key;

    if (!['home', 'store', 'game'].includes(page))
    {
        ambiance();
    }

    let body;

    try
    {
        body = await PAGES[page](arg);
    }
    catch (e)
    {
        body = [el('p', { className: 'empty', textContent: e.message })];
    }

    if (pageKey !== key)
    {
        return;
    } // une autre page a été ouverte entre-temps

    await changePage(
        () =>
        {
            const view = el('div', { className: 'page' }, ...body.filter(Boolean));
            $('main').replaceChildren(view);
            const name = page === 'game' && !same ? 'cover' : '';
            view.querySelector('.tourne .boite')?.style.setProperty('view-transition-name', name);

            document.querySelectorAll('#dock a').forEach((a) =>
            {
                if (a.getAttribute('href') === '#/' + page)
                {
                    return a.setAttribute('aria-current', 'page');
                }

                return a.removeAttribute('aria-current');
            });

            if (!same)
            {
                scrollTo(0, 0);
            }

            refreshStatus();

            if (!same)
            {
                reveal(view);
            }
        },
        !same && !!$('main').firstElementChild,
    );
}

addEventListener('hashchange', () =>
{
    if (!$('shell').hidden)
    {
        if ($('sheet').open)
        {
            $('sheet').close();
        }

        route();
    }
});

async function poll()
{
    clearTimeout(timer);
    let busy = false;

    try
    {
        let now;
        [devices, community, now] = await Promise.all([api('/devices'), api('/community'), api('/me')]);

        if (JSON.stringify(now) !== JSON.stringify(me))
        {
            const promoted = now.role !== me.role;
            me = now;
            renderMe();

            if (promoted && !location.hash.startsWith('#/edit'))
            {
                await route(true);
            }
        } // modifié ailleurs

        if (!device())
        {
            target = devices[0]?.id || '';
        }

        renderStatus();
        refreshStatus();
        await route();
        busy = devices.some((d) => d.pending || d.state?.jobs.some(isActive));
    }
    catch
    {
        /* nouvel essai au prochain passage */
    }

    clearTimeout(timer);

    if (!$('shell').hidden)
    {
        let delai;

        if (busy)
        {
            delai = 1500;
        }
        else if (document.hidden)
        {
            delai = 20000;
        }
        else
        {
            delai = 8000;
        }

        timer = setTimeout(poll, delai);
    }
}

async function start()
{
    me = await api('/me');
    [catalog, devices, community] = await Promise.all([api('/catalog'), api('/devices'), api('/community')]);

    if (!device())
    {
        target = devices[0]?.id || '';
    }

    $('auth').hidden = true;
    $('shell').hidden = false;
    renderMe();
    renderStatus();
    await route(true);
    poll();

    if (appOutdated())
    {
        toast("Une mise à jour de l'app est disponible dans les réglages.");
    }
}

(async () =>
{
    info = await api('/info');

    if (navigator.userAgent.includes('RaxoShareAndroid'))
    {
        info.hasInstaller = false;
    } // un .msi est inutile sur un téléphone

    if (info.needsSetup)
    {
        return signedOut();
    }

    try
    {
        await start();
    }
    catch
    {
        signedOut();
    }
})();
