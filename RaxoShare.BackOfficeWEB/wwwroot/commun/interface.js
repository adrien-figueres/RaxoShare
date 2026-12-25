'use strict';
const $ = (id) => document.getElementById(id);

/** Crée un élément ; les textes passent par textContent, jamais par innerHTML. */
function el(tag, props = {}, ...kids)
{
    const e = Object.assign(document.createElement(tag), props);
    e.append(...kids.flat().filter((k) => k != null && k !== false && k !== ''));
    return e;
}

const btn = (text, onclick, main) =>
    el('button', { type: 'button', className: 'btn' + (main ? ' main' : ''), textContent: text, onclick });

const field = (label, input) => el('label', {}, label, input);

const check = (text, checked, onchange) =>
    el('label', { className: 'check' }, el('input', { type: 'checkbox', checked, onchange }), text);

function size(n)
{
    const u = ['o', 'Ko', 'Mo', 'Go', 'To'];
    let i = 0;

    while (n >= 1024 && i < 4)
    {
        n /= 1024;
        i++;
    }

    return n.toLocaleString('fr-FR', { maximumFractionDigits: i && n < 10 ? 1 : 0 }) + ' ' + u[i];
}

const time = (s) =>
{
    if (s < 60)
    {
        return "moins d'une minute";
    }

    if (s < 3600)
    {
        return `${Math.floor(s / 60)} min`;
    }

    if (s < 36000)
    {
        return `${Math.floor(s / 3600)} h ${String(Math.floor(s / 60) % 60).padStart(2, '0')}`;
    }

    return `${Math.floor(s / 3600)} h`;
};

const plural = (n, one, many) => `${n} ${n < 2 ? one : many}`;

function when(text)
{
    const d = new Date(text);
    const hour = d.toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' });

    const day = (x) => new Date(x.getFullYear(), x.getMonth(), x.getDate());
    const days = Math.round((day(new Date()) - day(d)) / 864e5);

    if (days === 0)
    {
        return `aujourd'hui à ${hour}`;
    }

    if (days === 1)
    {
        return `hier à ${hour}`;
    }

    return d.toLocaleDateString('fr-FR', { day: 'numeric', month: 'long', year: 'numeric' });
}

/** Nom du jour : aujourd'hui, hier, puis la date. */
function dayName(text)
{
    const d = new Date(text);
    const day = (x) => new Date(x.getFullYear(), x.getMonth(), x.getDate());
    const days = Math.round((day(new Date()) - day(d)) / 864e5);

    if (days === 0)
    {
        return "aujourd'hui";
    }

    if (days === 1)
    {
        return 'hier';
    }

    return d.toLocaleDateString('fr-FR', {
        weekday: 'long',
        day: 'numeric',
        month: 'long',
        ...(d.getFullYear() !== new Date().getFullYear() && { year: 'numeric' }),
    });
}

/** Question à l'écran ; vrai si la personne accepte. Échap ou un clic à côté refuse. */
function ask(question, yes = 'Confirmer')
{
    return new Promise((done) =>
    {
        const d = $('question');
        const end = question.indexOf('?') + 1 || question.length;
        const title = el('h2', { id: 'question-titre', textContent: question.slice(0, end) });
        const more = question.slice(end).trim();

        d.returnValue = '';
        d.setAttribute('aria-labelledby', title.id);

        d.replaceChildren(
            title,
            ...(more ? [el('p', { textContent: more })] : []),
            el(
                'div',
                { className: 'actions' },
                btn(yes, () => d.close('oui'), true),
                btn('Annuler', () => d.close()),
            ),
        );

        d.onclick = (e) =>
        {
            if (e.target === d)
            {
                d.close();
            }
        };

        d.onclose = () => done(d.returnValue === 'oui');
        d.showModal();
    });
}

/** Petit formulaire à l'écran. fields : [clé, libellé, propriétés du champ, liste de choix ou groupe de boutons]. submit reçoit les valeurs saisies. */
function formDialog(title, fields, yes, submit)
{
    const d = $('question');

    const control = (p) =>
    {
        if (p instanceof Element)
        {
            return p;
        }

        if (Array.isArray(p))
        {
            return el(
                'select',
                {},
                p.map(([value, textContent]) => el('option', { value, textContent })),
            );
        }

        return el('input', p);
    };

    const inputs = fields.map(([key, label, p]) => [key, label, control(p)]);

    // Un groupe de boutons ne va pas dans un label : cliquer sur son titre choisirait le premier.
    const line = (label, input) =>
        input instanceof HTMLDivElement
            ? el('div', { className: 'champ' }, el('span', { textContent: label }), input)
            : field(label, input);

    const form = el(
        'form',
        {},
        inputs.map(([, label, input]) => line(label, input)),
        el(
            'div',
            { className: 'actions' },
            el('button', { className: 'btn main', textContent: yes }),
            btn('Annuler', () => d.close()),
        ),
    );

    form.onsubmit = (ev) =>
    {
        ev.preventDefault();
        d.close();
        submit(Object.fromEntries(inputs.map(([key, , input]) => [key, input.value])));
    };

    d.setAttribute('aria-label', title);
    d.onclose = null;

    d.onclick = (e) =>
    {
        if (e.target === d)
        {
            d.close();
        }
    };

    d.replaceChildren(el('h2', { textContent: title }), form);
    d.showModal();
}

async function api(path, method = 'GET', body)
{
    const raw = body instanceof Blob;

    const r = await fetch('/api' + path, {
        method,
        headers: { 'X-Raxo': '1', ...(body && !raw && { 'Content-Type': 'application/json' }) },
        body: raw ? body : body && JSON.stringify(body),
    });

    if (r.ok)
    {
        return r.status === 204 ? null : r.json();
    }

    let message;

    if (r.status === 429)
    {
        message = 'Trop de tentatives. Réessayez dans une minute.';
    }
    else
    {
        message = (await r.json().catch(() => ({}))).error || 'Le serveur a rencontré une erreur.';
    }

    if (r.status === 401 && !$('shell').hidden)
    {
        signedOut();
    }

    throw Object.assign(new Error(message), { status: r.status });
}

let toastTimer;

function toast(text)
{
    $('toast').hidden = true;
    void $('toast').offsetWidth; // relance l'animation d'arrivée
    $('toast').textContent = text;
    $('toast').hidden = false;
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => ($('toast').hidden = true), 4500);
}

const guard =
    (fn) =>
        async (...a) =>
        {
            try
            {
                return await fn(...a);
            }
            catch (e)
            {
                toast(e.message);
            }
        };

function face(name, color, media, px = 52, guest = false)
{
    let visage;

    if (media)
    {
        visage = el('img', { src: '/api/media/' + media, alt: '' });
    }
    else if (guest)
    {
        visage = '?';
    }
    else
    {
        visage = name[0].toUpperCase();
    }

    const f = el('span', { className: 'face' }, visage);

    f.style.background = color;
    f.style.setProperty('--s', px + 'px');
    return f;
}

/** Choisit une image et la redessine : elle est réduite et perd ses métadonnées (lieu, appareil…) avant l'envoi. */
function pickImage(width, height, crop)
{
    return new Promise((done, fail) =>
    {
        const input = el('input', { type: 'file', accept: 'image/*' });

        input.onchange = async () =>
        {
            try
            {
                const img = await createImageBitmap(input.files[0]).catch(() =>
                {
                    throw new Error('Cette image est illisible.');
                });

                const sx = width / img.width;
                const sy = height / img.height;
                const k = crop ? Math.max(sx, sy) : Math.min(1, sx, sy);

                const w = Math.round(img.width * k);
                const h = Math.round(img.height * k);

                const c = el('canvas', { width: crop ? width : w, height: crop ? height : h });
                c.getContext('2d').drawImage(img, (c.width - w) / 2, (c.height - h) / 2, w, h);

                c.toBlob(
                    (b) => (b ? done(b) : fail(new Error('Cette image est illisible.'))),
                    'image/jpeg',
                    0.9,
                );
            }
            catch (e)
            {
                fail(e);
            }
        };

        input.click();
    });
}
