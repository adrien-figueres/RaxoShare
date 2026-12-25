'use strict';

/* Backoffice, page API Externe : services de visuels, RetroAchievements et LEDBlinky. */
const PLAYERS = [
    ['', 'Aucun, téléchargement seulement'],
    ['dosbox', 'DOSBox, pour les jeux MS-DOS'],
    ['mame', "MAME, pour les jeux d'arcade"],
];

const outside = (href, text) =>
    el('a', { href, target: '_blank', rel: 'noopener noreferrer', textContent: text });

async function externalPage()
{
    const [retro, visuals] = await Promise.all([
        api('/admin/retro'),
        visualsParts(),
    ]);

    const badge = (on, text) => el('span', { className: on ? 'on' : 'muted', textContent: text });

    const user = el('input', { value: retro.user || '', maxLength: 40, required: true, autocomplete: 'off' });

    const key = el('input', {
        type: 'password',
        autocomplete: 'off',
        required: !retro.ready,
        placeholder: retro.ready ? 'Enregistrée. Laissez vide pour la garder.' : '',
    });

    const ra = el(
        'form',
        { className: 'service' },
        el(
            'header',
            {},
            el('h2', { textContent: 'RetroAchievements' }),
            badge(retro.ready, retro.ready ? 'Connecté' : 'Non connecté'),
        ),
        el('p', {
            textContent:
                'Affiche les succès sur la fiche des jeux, dans le launcher. Votre clé sert à tout le serveur ; chaque membre indique ensuite son propre pseudo dans ses réglages.',
        }),
        retro.ready &&
            el('p', {
                textContent: retro.members
                    ? plural(retro.members, 'membre a lié son compte.', 'membres ont lié leur compte.')
                    : "Aucun membre n'a encore lié son compte.",
            }),
        outside('https://retroachievements.org/settings', 'Obtenir une clé (« Web API Key »)'),
        field('Votre pseudo RetroAchievements', user),
        field("Clé d'API", key),
        founder() &&
            el(
                'div',
                { className: 'actions' },
                el('button', {
                    className: 'btn' + (retro.ready ? '' : ' main'),
                    textContent: retro.ready ? 'Enregistrer' : 'Connecter',
                }),
                retro.ready &&
                    btn(
                        'Déconnecter',
                        act(
                            'RetroAchievements est déconnecté.',
                            () => api('/admin/retro', 'DELETE'),
                            'Déconnecter RetroAchievements ? Votre clé est effacée. Les pseudos des membres sont conservés.',
                        ),
                    ),
            ),
    );

    ra.onsubmit = guard(async (ev) =>
    {
        ev.preventDefault();
        await api('/admin/retro', 'PUT', { user: user.value, key: key.value });
        toast('RetroAchievements est connecté.');
        await route(true);
    });

    if (!founder())
    {
        [user, key].forEach((x) => (x.disabled = true));
    }

    if (visuals.running)
    {
        setTimeout(() =>
        {
            if (
                location.hash === '#/external' &&
                !$('question').open &&
                !$('main').contains(document.activeElement?.closest('input'))
            )
            {
                route(true);
            }
        }, 2000);
    }

    return [
        el('h1', { textContent: 'API Externe' }),
        el('p', {
            className: 'muted',
            textContent:
                "Les services extérieurs que RaxoShare peut utiliser. Rien n'est contacté tant que vous ne l'avez pas connecté ici.",
        }),
        locked(),
        el(
            'section',
            {},
            el('h2', { textContent: 'Visuels des jeux' }),
            el('p', {
                className: 'muted',
                textContent:
                    "Jaquettes, affiches, fonds et logos. Le serveur n'envoie que le titre cherché, et seulement aux services connectés.",
            }),
        ),
        visuals.search,
        el('div', { className: 'deux' }, visuals.services),
        el(
            'section',
            {},
            el('h2', { textContent: 'Succès et éclairage' }),
            el(
                'p',
                { className: 'muted' },
                'Les émulateurs, DOSBox et MAME compris, ont maintenant ',
                el('a', { href: '#/emulateurs', textContent: 'leur propre page' }),
                '.',
            ),
        ),
        el(
            'div',
            { className: 'deux' },
            ra,
            el(
                'section',
                { className: 'service' },
                el('header', {}, el('h2', { textContent: 'LEDBlinky' }), badge(false, 'Sur chaque PC')),
                el('p', {
                    textContent:
                        "Allume les boutons d'une borne d'arcade selon le jeu. Il commande des LED branchées au PC du joueur : il se règle donc dans le launcher, Réglages, puis Services.",
                }),
                outside(
                    'https://www.ledblinky.net/Download.htm',
                    'Télécharger LEDBlinky sur son site officiel',
                ),
            ),
        ),
        visuals.without,
    ];
}

// ---------- envoi de dossiers entiers ----------
/** Fichiers d'un dépôt à la souris, dossiers compris : [{ file, dir }], dir étant relatif au dossier ouvert. */
async function droppedFiles(items)
{
    const out = [];
    const roots = [...items].map((i) => i.webkitGetAsEntry?.()).filter(Boolean);

    const read = async (entry, dir) =>
    {
        if (entry.isFile)
        {
            return out.push({ file: await new Promise((ok, no) => entry.file(ok, no)), dir });
        }

        const reader = entry.createReader();
        const here = dir ? dir + '/' + entry.name : entry.name;

        // Le navigateur donne le contenu d'un dossier par paquets de cent.
        for (;;)
        {
            const part = await new Promise((ok, no) => reader.readEntries(ok, no));

            if (!part.length)
            {
                break;
            }

            for (const e of part)
            {
                await read(e, here);
            }
        }
    };

    for (const r of roots)
    {
        await read(r, '');
    }

    return out;
}

const pickedFolder = (files) =>
    [...files].map((file) => ({ file, dir: file.webkitRelativePath.split('/').slice(0, -1).join('/') }));

/** Crée les dossiers nécessaires. Renvoie le vrai chemin de chacun, car le serveur peut corriger un nom. */
async function makeFolders(id, base, list)
{
    const made = new Map([['', base]]);

    for (const dir of [...new Set(list.map((x) => x.dir))].sort())
    {
        let at = '';

        for (const name of dir.split('/').filter(Boolean))
        {
            const next = at ? at + '/' + name : name;

            if (!made.has(next))
            {
                const parent = made.get(at);
                const q = `/shares/${id}/folder?path=${encodeURIComponent(parent)}`;

                try
                {
                    made.set(next, (await api(q, 'POST', { name })).path);
                }
                catch (e)
                {
                    if (e.status !== 409)
                    {
                        throw e;
                    }

                    made.set(next, parent ? parent + '/' + name : name);
                } // il existe déjà : on le complète
            }

            at = next;
        }
    }

    return made;
}
