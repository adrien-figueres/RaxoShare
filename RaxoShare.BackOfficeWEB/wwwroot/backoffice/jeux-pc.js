'use strict';
/* Backoffice : correction d'un jeu PC trouvé dans un dossier partagé : titre, programme, jaquette, masquer. */
const gameCover = (g, stamp) => `/api/admin/games/${g.id}/cover?v=${stamp}`;

function editGame(g, data)
{
    const d = $('question');
    const error = el('p', { className: 'error' });

    const title = el('input', { value: g.title, maxLength: 120, required: true });

    const exe = el(
        'select',
        {},
        g.programs.map((p) => el('option', { value: p, textContent: p })),
    );

    exe.value = g.exe;
    let hidden = g.hidden;
    const b = object3d('box', g.title, gameCover(g, Date.now()));

    if (data.flat)
    {
        b.classList.add('plat');
    }

    const save = async (body) =>
    {
        try
        {
            await api('/admin/games/' + g.id, 'PUT', body);
            d.close();
            toast('Jeu corrigé.');
            await route(true);
        }
        catch (e)
        {
            error.textContent = e.message;
        }
    };

    const form = el(
        'form',
        {
            onsubmit: (e) =>
            {
                e.preventDefault();
                save({ title: title.value, exe: exe.value, hidden });
            },
        },
        field('Titre', title),
        field(
            g.programs.length > 1
                ? `Programme du jeu (${g.programs.length} trouvés, le plus probable en premier)`
                : 'Programme du jeu',
            exe,
        ),
        check('Masquer ce jeu', hidden, (e) => (hidden = e.target.checked)),
        error,
        el(
            'div',
            { className: 'actions' },
            founder() && el('button', { className: 'btn main', textContent: 'Enregistrer' }),
            !g.known &&
                btn('Changer la jaquette', () =>
                {
                    d.close();
                    findVisual({ key: 'game:' + g.id, title: g.title, kind: 'games', group: 'Windows' });
                }),
            founder() &&
                g.edited &&
                btn('Annuler mes corrections', () => save({ title: null, exe: null, hidden: false })),
            btn('Fermer', () => d.close()),
        ),
    );

    if (!founder())
    {
        form.querySelectorAll('input, select').forEach((x) => (x.disabled = true));
    }

    d.className = 'ask large';
    d.setAttribute('aria-label', 'Corriger ' + g.title);
    d.onclose = null;

    d.onclick = (e) =>
    {
        if (e.target === d)
        {
            d.close();
        }
    };

    d.replaceChildren(
        el(
            'div',
            { className: 'corrige' },
            el('div', { className: 'vitrine-jeu' }, b),
            el(
                'div',
                {},
                el('h2', { textContent: g.title }),
                el('p', {
                    className: 'muted',
                    textContent: [g.folder, plural(g.files, 'fichier', 'fichiers'), size(g.size), g.maker]
                        .filter(Boolean)
                        .join(', '),
                }),
                g.known &&
                    el('p', {
                        className: 'muted',
                        textContent:
                            'Ce jeu est déjà dans LaunchBox : le launcher montre sa fiche LaunchBox, pas celle-ci.',
                    }),
                form,
            ),
        ),
    );

    d.showModal();
}
