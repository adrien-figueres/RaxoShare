'use strict';

/* Backoffice : objets en 3D, réglages d'un dossier partagé, envoi de fichiers et services de visuels. Chargé avant backoffice/backoffice.js, qui fournit icon(), pickFolder() et route(). */
const KINDS3D = {
    images: ['Images', 'Vos photos sur une pellicule', ['film'], 28],
    videos: ['Vidéos', 'Des boîtiers de DVD ou des cassettes', ['dvd', 'vhs'], 262],
    music: ['Musique', 'Des CD ou des cassettes audio', ['cd', 'tape'], 350],
    games: ['Jeux', 'Des boîtiers de jeux', ['box'], 150],
    files: ['Fichiers', 'Des classeurs et des documents', ['binder'], 70],
};

const LOOKS = {
    film: 'Pellicule',
    dvd: 'Boîtier DVD',
    vhs: 'Cassette vidéo',
    cd: 'CD',
    tape: 'Cassette audio',
    box: 'Boîtier de jeu',
    binder: 'Classeur',
};

const WHO = [
    ['guest', 'Tout le monde, invités compris'],
    ['member', 'Membres'],
    ['moderator', 'Modérateurs'],
    ['admin', 'Administrateurs'],
    ['founder', 'Fondateurs'],
];

const ICONS = {
    down: 'M12 4v11M7 10.4l5 5 5-5M5 19.6h14',
    pen: 'M4.4 19.6l.9-4L16 4.9l3.1 3.1L8.4 18.7zM13.6 7.3l3.1 3.1',
    bin: 'M5 7h14M9.4 7V4.6h5.2V7M7 7l.9 12.6h8.2L17 7',
    find: 'M10.6 17a6.4 6.4 0 1 0 0-12.8 6.4 6.4 0 0 0 0 12.8zM15.4 15.4l4.8 4.8',
};

const shareUrl = (id, what, path, more = '') =>
    `/api/shares/${id}/${what}?path=${encodeURIComponent(path)}${more}`;

const thumbUrl = (id, it, w) => shareUrl(id, 'thumb', it.path, `&w=${w}&v=${it.stamp}`);

// ---------- objets en relief ----------
const TINTS = {
    pdf: '#c8372d',
    doc: '#2b62b8',
    docx: '#2b62b8',
    odt: '#2b62b8',
    xls: '#23794a',
    xlsx: '#23794a',
    csv: '#23794a',
    ppt: '#c4572a',
    pptx: '#c4572a',
    zip: '#8a6414',
    '7z': '#8a6414',
    rar: '#8a6414',
    iso: '#4a5560',
};

/** Objet 3D. src : image de la face avant, ou rien pour un dessin au nom du fichier. */
function object3d(look, title, src, ext = '')
{
    const plain =
        {
            vhs: () => el('span', { className: 'etui' }, title, el('i', { textContent: 'VHS' })),
            tape: () => el('span', { className: 'bande' }, el('b', { textContent: title }), el('i')),
            binder: () => el('span', { className: 'rabat', textContent: title }),
            doc: () =>
            {
                const b = el('b', { textContent: ext.slice(0, 5).toUpperCase() || '?' });
                b.style.setProperty('--teinte', TINTS[ext] || '#6b5a86');
                return el('span', { className: 'page3d' }, b);
            },
        }[look] || (() => el('span', { className: 'sans', textContent: title }));

    const front = el(
        'span',
        { className: 'avant' },
        src && look !== 'tape' ? el('img', { src, alt: '', loading: 'lazy', draggable: false }) : plain(),
    );

    front
        .querySelector('img')
        ?.addEventListener('error', () => front.replaceChildren(plain()), { once: true });

    let inside;

    if (look === 'dvd' || look === 'cd')
    {
        inside = el('span', { className: 'galette' });
    }
    else if (look === 'vhs')
    {
        inside = el('span', { className: 'k7' });
    }
    else
    {
        inside = null;
    }

    const b = el(
        'span',
        { className: 'boite ' + (look === 'box' ? 'jeu3d' : look) },
        el('span', { className: 'ombre' }),
        el(
            'span',
            { className: 'solide' },
            inside,
            front,
            el('span', { className: 'tranche' }, el('b', { textContent: title })),
            el('span', { className: 'cote' }),
        ),
    );

    b.ariaHidden = 'true';
    return b;
}

function lookOf(share, it)
{
    if (it.type === 'image')
    {
        return 'photo';
    }

    if (share.kind === 'games' && !['video', 'audio', 'document'].includes(it.type))
    {
        return 'box';
    }

    if (it.type === 'folder')
    {
        return it.hasThumb && share.kind === 'videos' ? share.look : 'binder';
    }

    if (it.type === 'video')
    {
        if (share.kind === 'videos')
        {
            return share.look;
        }

        return 'dvd';
    }

    if (it.type === 'audio')
    {
        if (share.kind === 'music')
        {
            return share.look;
        }

        return 'cd';
    }

    return 'doc';
}

const extOf = (name) => (name.includes('.') ? name.split('.').pop().toLowerCase() : '');
const stemOf = (it) => it.title || (it.type === 'folder' ? it.name : it.name.replace(/\.[^.]+$/, ''));

/** Une vue de la pellicule. */
const frame = (src, number, props = {}) =>
    el(
        'button',
        { type: 'button', className: 'vue', ...props },
        el(
            'span',
            { className: 'film' },
            src ? el('img', { src, alt: '', loading: 'lazy', draggable: false }) : el('img', { alt: '' }),
            el('em', { textContent: `RAXO 400   ${number}` }),
        ),
    );

/** Pellicules pliées en accordéon, autant de vues par bande que la largeur le permet. imageOf donne l'adresse d'une photo, mark complète une vue. */
function filmStrips(share, items, open, tools, imageOf = (it) => thumbUrl(share.id, it, 640), mark)
{
    const area = el('div', { className: 'pellicules' });
    let last = 0;

    const lay = () =>
    {
        const per = Math.max(1, Math.floor((area.clientWidth - 78) / (232 * Math.cos((17 * Math.PI) / 180))));

        if (per === last || !area.clientWidth)
        {
            return;
        }

        last = per;
        const strips = [];

        for (let i = 0; i < items.length; i += per)
        {
            strips.push(
                el(
                    'div',
                    { className: 'pellicule' },
                    el(
                        'span',
                        { className: 'amorce', ariaHidden: 'true' },
                        el('b', { textContent: 'RaxoShare' }),
                    ),
                    items.slice(i, i + per).map((it, k) =>
                    {
                        const v = frame(it.hasThumb ? imageOf(it) : '', i + k + 1, {
                            ariaLabel: it.name,
                            title: it.name,
                            onclick: () => open(it, v),
                        });

                        mark?.(v, it);

                        v.oncontextmenu = (e) =>
                        {
                            e.preventDefault();
                            tools(it);
                        };

                        return v;
                    }),
                ),
            );
        }

        area.replaceChildren(...strips);
    };

    new ResizeObserver(lay).observe(area);
    return area;
}

/** Trois objets pour présenter un dossier. */
function shareDecor(s, previews = [])
{
    if (s.look === 'film')
    {
        return el(
            'span',
            { className: 'pellicule' },
            [0, 1, 2].map((i) =>
            {
                const f = frame(previews[i], i + 1);
                return el('span', { className: 'vue' }, ...f.childNodes);
            }),
        );
    }

    return [0, 1, 2].map((i) => object3d(s.look, s.name, previews[i]));
}

const previewsOf = (s) => (s.preview || []).slice(0, 3).map((p) => shareUrl(s.id, 'thumb', p, '&w=320'));

// ---------- réglages d'un dossier partagé ----------
/** Sans s : nouveau dossier, partagé avec tout le monde. place : emplacement de la bibliothèque, dont le dossier peut changer. */
function shareForm(s, place)
{
    const d = $('question');
    const v = { kind: 'files', look: 'binder', read: 'guest', write: 'admin', path: null, player: '', ...s };

    const name = el('input', { value: s?.name || '', maxLength: 50, required: true });
    const text = el('input', { value: s?.description || '', maxLength: 200 });

    const looks = el('fieldset', { className: 'choix' });
    const where = el('div', { className: 'form' });
    const error = el('p', { className: 'error' });

    const radio = (group, value, label, checked, pick, kind) =>
        el(
            'label',
            {},
            el('input', { type: 'radio', name: group, checked, onchange: pick }),
            shareDecor({ look: kind, name: '' }) instanceof Array
                ? object3d(kind, 'Raxo')
                : shareDecor({ look: kind }),
            label,
        );

    function showLooks()
    {
        const list = KINDS3D[v.kind][2];

        if (!list.includes(v.look))
        {
            v.look = list[0];
        }

        looks.hidden = list.length < 2;

        looks.replaceChildren(
            el('legend', { textContent: 'Apparence' }),
            ...list.map((l) => radio('look', l, LOOKS[l], l === v.look, () => (v.look = l), l)),
        );
    }

    const player = el(
        'select',
        { onchange: () => (v.player = player.value) },
        PLAYERS.map(([value, textContent]) => el('option', { value, textContent })),
    );

    const playerField = field('Émulateur', player);

    function showPlayer()
    {
        playerField.hidden = v.kind !== 'games' || !!place;

        if (v.kind !== 'games')
        {
            v.player = '';
        }

        player.value = v.player;
    }

    /** Une seule boîte de dialogue : le formulaire revient après le choix du dossier. */
    async function chooseFolder(from)
    {
        const keep = [...d.childNodes];
        const path = await pickFolder('Dossier à partager', from);

        d.className = 'ask large';
        d.replaceChildren(...keep);
        d.onclose = null;
        d.showModal();
        return path;
    }

    const move = guard(async (path) =>
    {
        d.close();
        await movePlace(place.id, path);
    });

    function showPlace()
    {
        if (place)
        {
            return where.replaceChildren(
                el('p', { className: 'muted', textContent: 'Dossier : ' + place.path }),
                el(
                    'div',
                    { className: 'actions' },
                    btn('Choisir un autre dossier', async () =>
                    {
                        const path = await chooseFolder(place.path);

                        if (path)
                        {
                            await move(path);
                        }
                    }),
                    place.custom && place.default
                        ? btn("Revenir au dossier d'origine", () => move(null))
                        : '',
                ),
            );
        }

        if (s)
        {
            return where.replaceChildren(el('p', { className: 'muted', textContent: 'Dossier : ' + s.path }));
        }

        where.replaceChildren(
            check('Partager un dossier qui existe déjà sur le serveur', !!v.path, async (e) =>
            {
                if (!e.target.checked)
                {
                    v.path = null;
                    write.value = v.write = 'admin';
                    return showPlace();
                }

                const path = await chooseFolder('');

                if (path)
                {
                    v.path = path;
                    write.value = v.write = '';
                } // un dossier existant est d'abord proposé en lecture seule

                if (path && !name.value)
                {
                    name.value = path.split(/[\\/]/).filter(Boolean).pop() || '';
                }

                showPlace();
            }),
            el('p', {
                className: 'muted',
                textContent: v.path
                    ? 'Dossier : ' + v.path
                    : 'Sinon, le serveur crée un dossier neuf dans son espace de stockage.',
            }),
        );
    }

    const select = (value, options, set) =>
    {
        const x = el(
            'select',
            { onchange: () => set(x.value) },
            options.map(([o, t]) => el('option', { value: o, textContent: t })),
        );

        x.value = value;
        return x;
    };

    const read = select(v.read, WHO, (x) => (v.read = x));
    const write = select(v.write, [['', 'Personne, lecture seule'], ...WHO.slice(1)], (x) => (v.write = x));

    const kinds = el(
        'fieldset',
        { className: 'choix' },
        el('legend', { textContent: 'Présentation' }),
        Object.entries(KINDS3D).map(([k, [label, , l]]) =>
            radio(
                'kind',
                k,
                label,
                k === v.kind,
                () =>
                {
                    v.kind = k;
                    showLooks();
                    showPlayer();
                },
                l[0],
            ),
        ),
    );

    showLooks();
    showPlayer();
    showPlace();

    const form = el(
        'form',
        {},
        field('Nom', name),
        field('Description (facultative)', text),
        kinds,
        el('p', {
            className: 'muted',
            textContent:
                'Le dossier accepte tous les types de fichiers. Dans un dossier de jeux ouvert à tout le monde, les programmes trouvés rejoignent la bibliothèque.',
        }),
        looks,
        playerField,
        where,
        s?.detailed
            ? el('p', {
                className: 'muted',
                textContent: 'Ce dossier a des droits détaillés : ils se règlent avec le bouton « Droits ».',
            })
            : el(
                'div',
                { className: 'trois' },
                field('Qui peut ouvrir', read),
                field('Qui peut ajouter des fichiers', write),
            ),
        !s &&
            el('p', {
                className: 'muted',
                textContent:
                    'Une fois le dossier partagé, le bouton « Droits » permet de régler chaque rôle, chaque compte et chaque sous-dossier.',
            }),
        error,
        el(
            'div',
            { className: 'actions' },
            el('button', { className: 'btn main', textContent: s ? 'Enregistrer' : 'Partager ce dossier' }),
            btn('Annuler', () => d.close()),
        ),
    );

    form.onsubmit = async (ev) =>
    {
        ev.preventDefault();
        error.textContent = '';

        try
        {
            const r = await api('/admin/shares' + (s ? '/' + s.id : ''), s ? 'PUT' : 'POST', {
                name: name.value,
                description: text.value,
                kind: v.kind,
                look: v.look,
                read: v.read,
                write: v.write,
                path: v.path,
                player: v.player,
            });

            d.close();

            let message;

            if (s)
            {
                message = 'Dossier modifié.';
            }
            else if (v.path)
            {
                message = 'Dossier partagé.';
            }
            else
            {
                message = 'Dossier créé. Déposez-y vos fichiers.';
            }

            toast(message);

            if (v.kind === 'games')
            {
                searchGames();
            }

            if (s)
            {
                await route(true);
            }
            else
            {
                location.hash = folderLink('share:' + r.path);
            }
        }
        catch (e)
        {
            error.textContent = e.message;
        }
    };

    d.className = 'ask large';
    d.setAttribute('aria-label', s ? 'Modifier le dossier' : 'Ajouter un dossier');
    d.onclose = null;
    d.onclick = null;
    d.replaceChildren(el('h2', { textContent: s ? 'Modifier le dossier' : 'Ajouter un dossier' }), form);
    d.showModal();
}

/** Les programmes arrivés dans un dossier de jeux deviennent des jeux sans attendre le prochain parcours. */
const searchGames = () =>
    api('/admin/games/scan', 'POST').catch(() =>
    {
        /* le parcours régulier s'en chargera */
    });

// ---------- lecture et envoi ----------
function player(share, it)
{
    const src = shareUrl(share.id, 'file', it.path, '&show=true');
    const ext = extOf(it.name);

    let view;

    if (it.type === 'image')
    {
        view = el('img', { src: it.hasThumb ? thumbUrl(share.id, it, 1600) : src, alt: it.name });
    }
    else if (it.type === 'video' && ['mp4', 'm4v', 'webm'].includes(ext))
    {
        view = el('video', { src, controls: true, autoplay: true });
    }
    else if (it.type === 'audio' && ['mp3', 'm4a', 'ogg', 'opus', 'flac', 'wav'].includes(ext))
    {
        view = el('audio', { src, controls: true, autoplay: true });
    }
    else
    {
        view = null;
    }

    if (!view)
    {
        el('a', { href: shareUrl(share.id, 'file', it.path), download: it.name }).click();
        return;
    }

    const d = $('sheet');
    d.className = 'lecteur';
    d.setAttribute('aria-label', it.name);

    d.onclick = (e) =>
    {
        if (e.target === d)
        {
            d.close();
        }
    };

    d.onclose = () => d.replaceChildren(); // coupe la lecture

    d.replaceChildren(
        view,
        el(
            'footer',
            {},
            el('strong', { textContent: stemOf(it) }),
            el('a', {
                className: 'btn',
                href: shareUrl(share.id, 'file', it.path),
                download: it.name,
                textContent: 'Télécharger',
            }),
            btn('Fermer', () => d.close()),
        ),
    );

    d.showModal();
}

/** files : fichiers, ou { file, dir } pour garder les sous-dossiers. */
function upload(share, path, list, box, replace = false)
{
    const files = list.map((x) => x.file || x);
    const dirs = list.map((x) => x.dir || '');

    let done = 0;
    let folders;

    const total = files.reduce((n, f) => n + f.size, 0);
    const text = el('strong');
    const bar = el('progress', { max: total || 1, value: 0, ariaLabel: 'Envoi' });

    let request;
    let stopped = false;

    box.replaceChildren(
        text,
        bar,
        el(
            'div',
            {},
            btn('Interrompre', () =>
            {
                stopped = true;
                request?.abort();
            }),
        ),
    );

    box.hidden = false;

    const send = (f) =>
        new Promise((ok, fail) =>
        {
            const x = (request = new XMLHttpRequest());

            x.open(
                'PUT',
                shareUrl(
                    share.id,
                    'file',
                    folders.get(dirs[files.indexOf(f)]),
                    '&name=' + encodeURIComponent(f.name) + (replace ? '&replace=true' : ''),
                ),
            );

            x.setRequestHeader('X-Raxo', '1');
            x.upload.onprogress = (e) => (bar.value = done + e.loaded);

            x.onload = () =>
            {
                if (x.status < 300)
                {
                    return ok();
                }

                let m;

                try
                {
                    m = JSON.parse(x.responseText).error;
                }
                catch
                {
                    /* réponse sans message */
                }

                fail(new Error(m || `${f.name} n'a pas pu être envoyé.`));
            };

            x.onerror = () => fail(new Error('La connexion au serveur a été coupée.'));
            x.onabort = () => fail(new Error('Envoi interrompu.'));
            x.send(f);
        });

    return (async () =>
    {
        try
        {
            text.textContent = 'Préparation des dossiers…';

            folders = await makeFolders(
                share.id,
                path,
                list.map((x) => ({ dir: x.dir || '' })),
            );

            for (const [i, f] of files.entries())
            {
                if (stopped)
                {
                    break;
                }

                text.textContent = `Envoi de ${f.name} (${i + 1} sur ${files.length})`;
                await send(f);
                done += f.size;
                bar.value = done;
            }

            toast(plural(files.length, 'fichier envoyé', 'fichiers envoyés') + '.');
        }
        catch (e)
        {
            toast(e.message);
        }

        if (share.kind === 'games')
        {
            searchGames();
        }

        box.hidden = true;
        await route(true);
    })();
}

// ---------- services de visuels ----------
function findVisual(target)
{
    const d = $('question');

    const q = el('input', {
        type: 'search',
        value: target.title,
        ariaLabel: 'Titre à chercher',
        required: true,
    });

    const out = el('div', { className: 'trouvailles' });
    const note = el('p', { className: 'muted' });

    const search = async (ev) =>
    {
        ev?.preventDefault();
        note.textContent = 'Recherche…';
        out.replaceChildren();

        try
        {
            const list = await api(
                `/admin/visuals/search?kind=${target.kind}&q=${encodeURIComponent(q.value)}&platform=${encodeURIComponent(target.group || '')}&rom=${encodeURIComponent(target.rom || '')}`,
            );

            if (list.length)
            {
                note.textContent = 'Choisissez le bon titre.';
            }
            else
            {
                note.textContent = 'Aucun résultat. Essayez un titre plus court, ou en anglais.';
            }

            out.replaceChildren(
                ...list.map((c) =>
                    el(
                        'button',
                        {
                            type: 'button',
                            onclick: async () =>
                            {
                                note.textContent = 'Téléchargement des visuels…';

                                try
                                {
                                    await api('/admin/visuals/apply', 'POST', {
                                        key: target.key,
                                        token: c.token,
                                    });

                                    d.close();
                                    toast('Visuels enregistrés.');
                                    await route(true);
                                }
                                catch (e)
                                {
                                    note.textContent = e.message;
                                }
                            },
                        },
                        c.hasCover
                            ? el('img', {
                                src: '/api/admin/visuals/preview/' + c.token,
                                alt: '',
                                loading: 'lazy',
                            })
                            : el('span', { className: 'muted', textContent: 'Sans image' }),
                        el(
                            'span',
                            {},
                            c.title,
                            el('small', { textContent: [c.year, c.provider].filter(Boolean).join(', ') }),
                        ),
                    ),
                ),
            );
        }
        catch (e)
        {
            note.textContent = e.message;
        }
    };

    d.className = 'ask large';
    d.onclose = null;

    d.onclick = (e) =>
    {
        if (e.target === d)
        {
            d.close();
        }
    };

    d.setAttribute('aria-label', 'Chercher un visuel');

    d.replaceChildren(
        el('h2', { textContent: 'Chercher un visuel' }),
        el(
            'form',
            { className: 'chemin', onsubmit: search },
            field('Titre', q),
            el(
                'div',
                { className: 'actions' },
                el('button', { className: 'btn main', textContent: 'Chercher' }),
                btn(
                    'Retirer le visuel téléchargé',
                    act('Visuel retiré.', async () =>
                    {
                        await api('/admin/visuals?key=' + encodeURIComponent(target.key), 'DELETE');
                        d.close();
                    }),
                ),
                btn('Fermer', () => d.close()),
            ),
        ),
        note,
        out,
    );

    d.showModal();
    search();
}

/** Partie « visuels » de la page API Externe : recherche en cours, services, éléments sans visuel. */
async function visualsParts()
{
    const [list, status, missing] = await Promise.all([
        api('/admin/providers'),
        api('/admin/visuals'),
        api('/admin/visuals/missing'),
    ]);

    const active = (kind) => list.some((p) => p.enabled && p.kinds.includes(kind));
    const any = list.some((p) => p.enabled);

    const service = (p) =>
    {
        const inputs = p.fields.map((f) => [
            f.id,
            f.label,
            el('input', {
                type: 'password',
                autocomplete: 'off',
                placeholder: p.ready ? 'Enregistrée. Laissez vide pour la garder.' : '',
            }),
        ]);

        const keys = () => Object.fromEntries(inputs.map(([id, , i]) => [id, i.value]));
        const save = (enabled) => api('/admin/providers/' + p.id, 'PUT', { enabled, keys: keys() });

        let etatFournisseur;

        if (p.enabled)
        {
            etatFournisseur = 'Connecté';
        }
        else if (p.ready)
        {
            etatFournisseur = 'En pause';
        }
        else
        {
            etatFournisseur = 'Non connecté';
        }

        const form = el(
            'form',
            { className: 'service' },
            el(
                'header',
                {},
                el('h2', { textContent: p.name }),
                el('span', {
                    className: p.enabled ? 'on' : 'muted',
                    textContent: etatFournisseur,
                }),
            ),
            el('p', { textContent: p.description }),
            el('a', {
                href: p.website,
                target: '_blank',
                rel: 'noopener noreferrer',
                textContent: 'Obtenir une clé',
            }),
            inputs.map(([, label, i]) => field(label, i)),
            founder() &&
                el(
                    'div',
                    { className: 'actions' },
                    el('button', {
                        className: 'btn' + (p.enabled ? '' : ' main'),
                        textContent: p.enabled ? 'Enregistrer' : 'Connecter',
                    }),
                    p.enabled &&
                        btn(
                            'Mettre en pause',
                            act('Service en pause.', () => save(false)),
                        ),
                    p.ready &&
                        btn(
                            'Effacer les clés',
                            act(
                                'Clés effacées.',
                                () => api('/admin/providers/' + p.id, 'DELETE'),
                                `Effacer les clés de ${p.name} ? Les visuels déjà téléchargés sont conservés.`,
                            ),
                        ),
                ),
        );

        // Connecter vérifie les clés tout de suite : un refus remet le service en pause.
        form.onsubmit = guard(async (ev) =>
        {
            ev.preventDefault();
            await save(true);

            try
            {
                await api(`/admin/providers/${p.id}/test`, 'POST');
                toast(`${p.name} est connecté.`);
            }
            catch (e)
            {
                await api('/admin/providers/' + p.id, 'PUT', { enabled: false });
                toast(e.message);
            }

            await route(true);
        });

        if (!founder())
        {
            inputs.forEach(([, , i]) => (i.disabled = true));
        }

        return form;
    };

    const shown = missing.slice(0, 200);
    let titreRecherche;

    if (status.running)
    {
        titreRecherche = 'Recherche en cours';
    }
    else if (missing.length)
    {
        titreRecherche = plural(missing.length, 'élément sans visuel', 'éléments sans visuel');
    }
    else
    {
        titreRecherche = 'Tout a déjà un visuel';
    }

    const search = el(
        'div',
        { className: 'etat' + (any ? '' : ' alerte') },
        el('span', { className: 'voyant' }),
        el(
            'div',
            {},
            el('h2', {
                textContent: titreRecherche,
            }),
            el('p', {
                textContent: status.running
                    ? `${status.done} sur ${status.total}, ${plural(status.found, 'trouvé', 'trouvés')} : ${status.current}`
                    : status.error ||
                      (any
                          ? `${plural(status.stored, 'fiche complétée', 'fiches complétées')} jusqu'ici.`
                          : 'Connectez un service pour commencer.'),
            }),
        ),
        el(
            'div',
            { className: 'actions' },
            status.running
                ? btn(
                    'Interrompre',
                    act('Interruption demandée.', () => api('/admin/visuals/cancel', 'POST')),
                )
                : any &&
                      missing.length > 0 &&
                      btn(
                          'Tout chercher',
                          act('Recherche lancée.', () => api('/admin/visuals/fill', 'POST')),
                          true,
                      ),
        ),
    );

    const without =
        shown.length > 0 &&
        el(
            'section',
            {},
            el('h2', { textContent: 'Sans visuel' }),
            el('p', {
                className: 'muted',
                textContent:
                    "La recherche automatique ne retient qu'un titre identique. Pour les autres, choisissez vous-même.",
            }),
            el('br'),
            el(
                'div',
                { className: 'lignes' },
                shown.map((t) =>
                    el(
                        'div',
                        { className: 'ligne' },
                        el(
                            'div',
                            {},
                            el('strong', { textContent: t.title }),
                            el('small', { textContent: t.group }),
                        ),
                        active(t.kind) && btn('Chercher', () => findVisual(t)),
                    ),
                ),
            ),
            missing.length > shown.length &&
                el('p', {
                    className: 'muted',
                    textContent: `Et ${missing.length - shown.length} autres.`,
                }),
        );

    return { running: status.running, search, services: list.map(service), without };
}
