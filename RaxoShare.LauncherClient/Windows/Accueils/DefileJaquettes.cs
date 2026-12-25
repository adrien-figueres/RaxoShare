using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Jaquettes en perspective avec leur reflet. Dessiné d'un bloc : des centaines de jeux défilent sans ralentir.
/// </summary>
sealed class DefileJaquettes : Control
{
    static readonly IBrush Fondu = new LinearGradientBrush
    {
        StartPoint = new(0, 0, RelativeUnit.Relative),
        EndPoint = new(0, 1, RelativeUnit.Relative),
        GradientStops = { new(Color.Parse("#00000000"), .5), new(Color.Parse("#66000000"), 1) },
    }.ToImmutable();

    readonly SessionLauncher _session;
    readonly Dictionary<string, Bitmap?> _jaquettes = [];
    readonly List<(int Index, Rect Area)> _touches = [];
    readonly Stopwatch _horloge = new();
    List<InfosJeu> _jeux = [];

    double _position;
    double _arrivee;
    double _dernier;

    bool _enCours;
    public event Action<InfosJeu, int, int>? Chosen;
    public event Action<InfosJeu>? Opened;

    public DefileJaquettes(SessionLauncher session)
    {
        _session = session;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

        PointerWheelChanged += (_, evenement) =>
        {
            Step(evenement.Delta.Y < 0 ? 1 : -1);
            evenement.Handled = true;
        };

        PointerPressed += (_, evenement) =>
        {
            var point = evenement.GetPosition(this);

            var touche = _touches
                .AsEnumerable()
                .Reverse()
                .Where(zone => zone.Area.Contains(point))
                .Select(zone => (int?)zone.Index)
                .FirstOrDefault();

            if (touche is not { } i)
            {
                return;
            }

            evenement.Handled = true;

            if (i == (int)_arrivee)
            {
                Open();
            }
            else
            {
                Aller(i);
            }
        };
    }

    public void Fill(List<InfosJeu> jeux, int position)
    {
        _jeux = jeux;
        _position = _arrivee = -1;
        Aller(Math.Clamp(position, 0, Math.Max(0, jeux.Count - 1)), true);
    }

    public bool Step(int sens)
    {
        Aller((int)_arrivee + sens);
        return true;
    }

    public bool Open()
    {
        if (_jeux.Count > 0)
        {
            Opened?.Invoke(_jeux[(int)_arrivee]);
        }

        return true;
    }

    void Aller(int i, bool maintenant = false)
    {
        if (_jeux.Count == 0)
        {
            return;
        }

        i = Math.Clamp(i, 0, _jeux.Count - 1);

        if (i == (int)_arrivee && !maintenant)
        {
            return;
        }

        _arrivee = i;

        if (maintenant)
        {
            _position = i;
        }
        else
        {
            SonsInterface.Play(GesteInterface.Survol);
        }

        Chosen?.Invoke(_jeux[i], i, _jeux.Count);

        if (!FonctionsWindows.Animations)
        {
            _position = _arrivee;
            InvalidateVisual();
            return;
        }

        InvalidateVisual();

        if (_enCours)
        {
            return;
        }

        _enCours = true;
        _horloge.Restart();
        _dernier = 0;
        Avancer();
    }

    void Avancer()
    {
        if (TopLevel.GetTopLevel(this) is not { } haut)
        {
            _enCours = false;
            _position = _arrivee;
            return;
        }

        haut.RequestAnimationFrame(_ =>
        {
            var maintenant = _horloge.Elapsed.TotalSeconds;
            _position += (_arrivee - _position) * (1 - Math.Exp(-(maintenant - _dernier) * 9));
            _dernier = maintenant;

            if (Math.Abs(_arrivee - _position) < .002)
            {
                _position = _arrivee;
                _enCours = false;
            }

            InvalidateVisual();

            if (_enCours)
            {
                Avancer();
            }
        });
    }

    async void Charger(InfosJeu jeu)
    {
        _jaquettes[jeu.Id] = null;
        var jaquette = await _session.Cover(jeu, 700);

        // Appelé pendant le dessin : une jaquette déjà en mémoire arrive aussitôt, or on ne peut pas redemander un
        // dessin à ce moment-là.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _jaquettes[jeu.Id] = jaquette;
            InvalidateVisual();
        });
    }

    public override void Render(DrawingContext c)
    {
        double largeur = Bounds.Width;
        double hauteur = Bounds.Height;
        double oeil = 1500;
        c.FillRectangle(Brushes.Transparent, new Rect(0, 0, largeur, hauteur));
        _touches.Clear();

        if (_jeux.Count == 0 || hauteur < 60)
        {
            return;
        }

        double hauteurCourante = Math.Min(hauteur * .70, 470);
        double sol = Math.Min(hauteur * .80, hauteur - 20);
        double cx = largeur / 2;

        var proche = Enumerable
            .Range(0, _jeux.Count)
            .Where(i => Math.Abs(i - _position) < 9)
            .OrderByDescending(i => Math.Abs(i - _position))
            .ToList();

        foreach (var i in proche)
        {
            var jeu = _jeux[i];

            if (!_jaquettes.TryGetValue(jeu.Id, out var image))
            {
                if (jeu.HasCover)
                {
                    Charger(jeu);
                }
                else
                {
                    _jaquettes[jeu.Id] = null;
                }
            }

            var boite = Boitier.For(jeu.Platform);
            double hauteurCarte = hauteurCourante * Math.Clamp(boite.H / 190, .62, 1);
            double largeurCarte = hauteurCarte * boite.W / boite.H;
            double ecart = i - _position;
            double cote = Math.Clamp(ecart, -1, 1);
            double angle = -cote * 58 * Math.PI / 180;
            double cosinus = Math.Cos(angle);
            double sinus = Math.Sin(angle);
            double x = cote * hauteurCourante * .60 + (ecart - cote) * hauteurCourante * .235;
            double z = -Math.Abs(cote) * 190 - Math.Abs(ecart - cote) * 26;
            double x0 = x - largeurCarte / 2 * cosinus;
            double z0 = z - largeurCarte / 2 * sinus;
            double k0 = 1 - z0 / oeil;
            var opacite = Math.Clamp(8.6 - Math.Abs(ecart), 0, 1);

            Matrix M(bool miroir) =>
                new(
                    cosinus - cx * sinus / oeil,
                    -sol * sinus / oeil,
                    -sinus / oeil,
                    0,
                    miroir ? -1 : 1,
                    0,
                    x0 + cx * k0,
                    (miroir ? hauteurCarte + 5 : -hauteurCarte) + sol * k0,
                    k0
                );

            void DessinerFace(Rect zone)
            {
                if (image is not null)
                {
                    c.DrawImage(image, zone);
                }
                else
                {
                    c.FillRectangle(new SolidColorBrush(Color.Parse("#12302b")), zone);

                    c.DrawText(
                        new FormattedText(
                            jeu.Title,
                            CultureInfo.CurrentCulture,
                            FlowDirection.LeftToRight,
                            new Typeface(Ui.Display),
                            26,
                            Ui.Ink
                        )
                        {
                            MaxTextWidth = Math.Max(20, zone.Width - 40),
                            MaxLineCount = 5,
                            Trimming = TextTrimming.CharacterEllipsis,
                        },
                        new Point(20, 26)
                    );
                }
            }

            var zoneCourante = new Rect(0, 0, largeurCarte, hauteurCarte);

            using (c.PushOpacity(opacite))
            {
                using (c.PushTransform(M(true)))
                {
                    using (c.PushOpacityMask(Fondu, zoneCourante))
                    {
                        DessinerFace(zoneCourante);
                    }
                }

                using (c.PushTransform(M(false)))
                {
                    DessinerFace(zoneCourante);
                    c.FillRectangle(new SolidColorBrush(Colors.Black, .42 * Math.Abs(cote)), zoneCourante);

                    c.DrawRectangle(
                        null,
                        new Pen(new SolidColorBrush(Color.Parse("#86d83c"), 1 - Math.Min(1, Math.Abs(ecart) * 2)), 3),
                        zoneCourante.Inflate(3)
                    );
                }
            }

            double gauche = cx + x0 / k0;
            double droite = cx + (x0 + largeurCarte * cosinus) / (k0 - largeurCarte * sinus / oeil);

            _touches.Add(
                (i, new Rect(Math.Min(gauche, droite), sol - hauteurCarte, Math.Abs(droite - gauche), hauteurCarte))
            );
        }
    }
}
