using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RaxoShare.Commun;

namespace RaxoShare.LauncherClient;

/// <summary>Boîte de jeu en relief : jaquette, tranche et dos projetés en perspective.
/// Elle se tourne vers la souris, se soulève au survol, et peut être manipulée (Turntable).</summary>
sealed class Boite3D : Control
{
    static double Repos => ThemeLauncher.Current.Flat ? 0 : 24;
    readonly bool _aPlat;

    static readonly IBrush Ombre = new RadialGradientBrush
    {
        GradientStops = { new(Color.Parse("#A0000000"), 0), new(Color.Parse("#00000000"), 1) },
    }.ToImmutable();

    static readonly IBrush OmbreTranche = Degrade(("#6B000000", 0), ("#1F000000", .7), ("#29FFFFFF", 1));
    static readonly IBrush OmbreCote = Degrade(("#59000000", 0), ("#24FFFFFF", .5), ("#59000000", 1));
    static readonly IBrush OmbreCouvercle = Degrade(("#38FFFFFF", 0), ("#0DFFFFFF", 1));
    static readonly IBrush Charniere = Degrade(("#33FFFFFF", 0), ("#00FFFFFF", 1));

    static readonly IPen Bord = new Pen(new SolidColorBrush(Color.Parse("#30FFFFFF")), 1).ToImmutable();
    static Typeface Face => new(Ui.Display, FontStyle.Normal, ThemeLauncher.Current.TitleWeight);
    static Typeface Petit => new(Ui.Body, FontStyle.Normal, FontWeight.Bold);

    static IBrush Degrade(params (string Color, double At)[] etapesDegrade)
    {
        var degrade = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(1, 0, RelativeUnit.Relative),
        };

        foreach (var (couleur, position) in etapesDegrade)
        {
            degrade.GradientStops.Add(new(Color.Parse(couleur), position));
        }

        return degrade.ToImmutable();
    }

    readonly InfosJeu? _jeu;
    readonly string _titre;
    readonly int _motif;
    readonly double _unite;
    readonly Action<DrawingContext, Rect>? _face;
    readonly Action<DrawingContext, Rect, double, double>? _interieur;
    readonly Stopwatch _horloge = new();

    Bitmap? _devant;
    Bitmap? _tranche;
    Bitmap? _retour;

    Spring _lacet;
    Spring _tangage;
    Spring _levee;

    double _repos = Repos;
    double _dernier;
    double _temps;

    bool _enCours;
    bool _tenue;

    Point _prise;

    double _lacetPris;
    double _tangagePris;

    struct Spring
    {
        public double Value;
        public double Target;
        public double Speed;

        /// <summary>Ressort légèrement amorti ; vrai tant qu'il bouge.</summary>
        public bool Step(double duree, double raideur, double amortissement)
        {
            Speed += (raideur * (Target - Value) - amortissement * Speed) * duree;
            Value += Speed * duree;

            if (Math.Abs(Target - Value) > .02 || Math.Abs(Speed) > .05)
            {
                return true;
            }

            Value = Target;
            Speed = 0;
            return false;
        }
    }

    public Boitier Case { get; }

    /// <summary>Boîtier 2D, choisi par le serveur pour ce jeu.</summary>
    public bool Flat => _jeu?.Flat == true;

    /// <summary>Flotte doucement, comme la boîte en vedette.</summary>
    public bool Floating { get; init; }

    /// <param name="unite">Pixels par millimètre.</param>
    /// <param name="motif">Boîte de décor (1 à 4), sans jeu.</param>
    public Boite3D(
        SessionLauncher? session,
        InfosJeu? jeu,
        double unite,
        string? titre = null,
        bool entier = false,
        int motif = 0
    )
    {
        _jeu = jeu;
        _titre = jeu?.Title ?? titre ?? "";
        _unite = unite;
        _motif = motif;
        Case = Boitier.For(jeu?.Platform);
        Width = Math.Round(Case.W * unite);
        Height = Math.Round(Case.H * unite);

        // La boîte de la fiche d'un jeu se manipule dans tous les thèmes, sauf si le serveur a choisi des boîtiers à
        // plat pour ce jeu.
        _aPlat =
            ThemeLauncher.Current.Flat && !entier
            || Flat;

        _lacet.Value = _lacet.Target = _repos = _aPlat ? 0 : Repos;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

        if (session is null || jeu is null)
        {
            return;
        }

        Charger(session.Cover(jeu, unite > 1.5 ? 700 : 420), image => _devant = image);

        if (jeu.HasSpine)
        {
            Charger(session.Art(jeu, ImagesJeu.Spine, unite > 1.5 ? 90 : 48), image => _tranche = image);
        }

        if (entier && jeu.HasBack)
        {
            Charger(session.Art(jeu, ImagesJeu.Back, 700), image => _retour = image);
        }
    }

    /// <summary>
    /// Objet d'un répertoire. face : dessin sans image ; inside : disque ou cassette, qui sort de sa boîte au survol.
    /// </summary>
    public Boite3D(
        Boitier boitier,
        double unite,
        string titre,
        Task<Bitmap?>? devant,
        Action<DrawingContext, Rect>? face,
        Action<DrawingContext, Rect, double, double>? interieur
    )
    {
        _titre = titre;
        _unite = unite;
        Case = boitier;
        _face = face;
        _interieur = interieur;
        Width = Math.Round(boitier.W * unite);
        Height = Math.Round(boitier.H * unite);
        _lacet.Value = _lacet.Target = Repos;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

        if (devant is not null)
        {
            Charger(devant, image => _devant = image);
        }
    }

    async void Charger(Task<Bitmap?> source, Action<Bitmap?> definir)
    {
        definir(await source);
        InvalidateVisual();
    }

    /// <summary>Orientation au repos, en degrés : 0 de face, positif pour montrer la tranche.</summary>
    public void Turn(double degres, bool maintenant = false)
    {
        if (_aPlat)
        {
            return;
        }

        _lacet.Target = _repos = degres;

        if (maintenant)
        {
            _lacet.Value = degres;
            _lacet.Speed = 0;
        }

        Reveiller();
    }

    public double Angle => _lacet.Target;

    /// <summary>Tour sur elle-même, pour une entrée en scène.</summary>
    public void Spin(double depart)
    {
        if (FonctionsWindows.Animations && !_aPlat)
        {
            _lacet.Value = depart;
            _lacet.Speed = 0;
            Reveiller();
        }
    }

    /// <summary>La boîte suit la souris au-dessus de cette zone (la carte entière, souvent).</summary>
    public Boite3D Follow(Control zone, double levee = 1)
    {
        zone.PointerMoved += (_, evenement) =>
        {
            var point = evenement.GetPosition(zone);

            if (!_aPlat)
            {
                _lacet.Target = (point.X / zone.Bounds.Width - .5) * 50;
                _tangage.Target = (.5 - point.Y / zone.Bounds.Height) * 22;
            }

            _levee.Target = levee;
            Reveiller();
        };

        zone.PointerExited += (_, _) => Calm();

        zone.GotFocus += (_, _) =>
        {
            if (zone.Classes.Contains(":focus-visible"))
            {
                _levee.Target = levee;
                Reveiller();
            }
        };

        zone.LostFocus += (_, _) => Calm();
        return this;

        void Calm()
        {
            _lacet.Target = _repos;
            _tangage.Target = 0;
            _levee.Target = 0;
            Reveiller();
        }
    }

    /// <summary>La boîte se manipule en la faisant glisser.</summary>
    public Boite3D Turntable()
    {
        if (Flat)
        {
            return this;
        }

        Cursor = new Cursor(StandardCursorType.Hand);

        PointerPressed += (_, evenement) =>
        {
            _tenue = true;
            _prise = evenement.GetPosition(this);
            _lacetPris = _lacet.Value;
            _tangagePris = _tangage.Value;
            evenement.Pointer.Capture(this);
            evenement.Handled = true;
        };

        PointerMoved += (_, evenement) =>
        {
            if (!_tenue)
            {
                return;
            }

            var deplacement = evenement.GetPosition(this) - _prise;
            _lacet.Value = _lacet.Target = _repos = _lacetPris + deplacement.X * .55;
            _lacet.Speed = 0;
            _tangage.Value = _tangage.Target = Math.Clamp(_tangagePris - deplacement.Y * .25, -28, 28);
            _tangage.Speed = 0;
            InvalidateVisual();
        };

        PointerReleased += (_, _) =>
        {
            _tenue = false;
            _tangage.Target = 0;
            Reveiller();
            Turned?.Invoke();
        };

        return this;
    }

    public event Action? Turned;
    public bool ShowsBack => Math.Cos(_lacet.Target * Math.PI / 180) < 0;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Reveiller();
    }

    void Reveiller()
    {
        if (!FonctionsWindows.Animations)
        {
            _lacet.Value = _lacet.Target;
            _tangage.Value = _tangage.Target;
            _levee.Value = _levee.Target;
            InvalidateVisual();
            return;
        }

        if (_enCours || TopLevel.GetTopLevel(this) is null)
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
            return;
        }

        haut.RequestAnimationFrame(_ =>
        {
            var maintenant = _horloge.Elapsed.TotalSeconds;
            var duree = Math.Min(.04, maintenant - _dernier);
            _dernier = maintenant;
            var deplacementEnCours = false;

            // Pas courts : le ressort reste stable même à faible cadence.
            for (var gauche = duree; gauche > 0; gauche -= .008)
            {
                var etape = Math.Min(.008, gauche);
                deplacementEnCours =
                    _lacet.Step(etape, 90, 15) | _tangage.Step(etape, 90, 15) | _levee.Step(etape, 210, 17);
            }

            // La boîte qui flotte se fige quand la fenêtre n'est pas au premier plan.
            var flotte = Floating && haut is Window { IsActive: true, IsVisible: true };

            if (flotte)
            {
                _temps += duree;
            }

            InvalidateVisual();

            if (deplacementEnCours || flotte)
            {
                Avancer();
            }
            else
            {
                _enCours = false;

                if (Floating && haut is Window fenetre)
                {
                    Relancer(fenetre);
                }
            }
        });
    }

    void Relancer(Window fenetre)
    {
        void SurChangement(object? source, EventArgs evenement)
        {
            fenetre.Activated -= SurChangement;
            Reveiller();
        }

        fenetre.Activated += SurChangement;
    }

    // ---------- dessin ----------
    readonly record struct P3(double X, double Y, double Z)
    {
        public static P3 operator +(P3 point, P3 second) =>
            new(point.X + second.X, point.Y + second.Y, point.Z + second.Z);

        public static P3 operator *(P3 point, double facteur) =>
            new(point.X * facteur, point.Y * facteur, point.Z * facteur);
    }

    public override void Render(DrawingContext c)
    {
        double largeur = Width;
        double hauteur = Height;
        double profondeur = Case.D * _unite;
        double oeil = 900 * _unite;
        double lacet = _lacet.Value * Math.PI / 180;
        double tangage = _tangage.Value * Math.PI / 180;
        double leve = _levee.Value;
        var echelle = 1 + .05 * leve;
        double cx = largeur / 2;
        double cy = hauteur / 2 - 14 * leve * Math.Min(1, _unite) - (Floating ? 6 + 9 * Math.Sin(_temps * 1.25) : 0);
        c.FillRectangle(Brushes.Transparent, new Rect(0, 0, largeur, hauteur)); // toute la surface réagit à la souris

        using (c.PushOpacity(Math.Clamp(1 - .45 * leve, 0, 1)))
        {
            var chute = Floating ? 20 * _unite : 0;

            c.DrawEllipse(
                Ombre,
                null,
                new Rect(
                    largeur * (.01 + .07 * leve),
                    hauteur - 8 * _unite + chute,
                    largeur * (1.05 - .14 * leve),
                    13 * _unite
                )
            );
        }

        P3 Pivoter(P3 point)
        {
            var x = point.X * Math.Cos(lacet) + point.Z * Math.Sin(lacet);
            var z = -point.X * Math.Sin(lacet) + point.Z * Math.Cos(lacet);

            return new(
                x,
                point.Y * Math.Cos(tangage) - z * Math.Sin(tangage),
                point.Y * Math.Sin(tangage) + z * Math.Cos(tangage)
            );
        }

        // Une face est un rectangle (origine, axe horizontal, axe vertical) ; sa projection est une matrice en
        // perspective.
        void DessinerCote(
            P3 origine,
            P3 largeurVers,
            P3 versLeBas,
            double largeurFace,
            double hauteurFace,
            Action<Rect> dessiner
        )
        {
            P3 origineCourante = (Pivoter(origine) + new P3(0, 0, -profondeur / 2)) * echelle;
            P3 point = Pivoter(largeurVers) * echelle;
            P3 second = Pivoter(versLeBas) * echelle;

            (double X, double Y) Flat(double taille, double positionY)
            {
                var pointCourant = origineCourante + point * taille + second * positionY;
                var facteur = oeil / (oeil - pointCourant.Z);
                return (pointCourant.X * facteur, pointCourant.Y * facteur);
            }

            var p0 = Flat(0, 0);
            var p1 = Flat(largeurFace, 0);
            var p2 = Flat(0, hauteurFace);

            if ((p1.X - p0.X) * (p2.Y - p0.Y) - (p1.Y - p0.Y) * (p2.X - p0.X) <= .5)
            {
                return; // vue de derrière
            }

            var matrice = new Matrix(
                (oeil * point.X - cx * point.Z) / oeil,
                (oeil * point.Y - cy * point.Z) / oeil,
                -point.Z / oeil,
                (oeil * second.X - cx * second.Z) / oeil,
                (oeil * second.Y - cy * second.Z) / oeil,
                -second.Z / oeil,
                (oeil * origineCourante.X + cx * (oeil - origineCourante.Z)) / oeil,
                (oeil * origineCourante.Y + cy * (oeil - origineCourante.Z)) / oeil,
                (oeil - origineCourante.Z) / oeil
            );

            using (c.PushTransform(matrice))
            {
                dessiner(new Rect(0, 0, largeurFace, hauteurFace));
            }
        }

        P3 droite = new(1, 0, 0);
        P3 gauche = new(-1, 0, 0);
        P3 versLeBasCourants = new(0, 1, 0);
        P3 proche = new(0, 0, 1);
        P3 loin = new(0, 0, -1);
        double x0 = -largeur / 2;
        double y0 = -hauteur / 2;
        double z0 = profondeur / 2;
        var plastique = new SolidColorBrush(Case.Plastic);

        // Ce qui sort de la boîte est au milieu de son épaisseur : les faces de devant le recouvrent ensuite.
        if (_interieur is not null && leve > .01)
        {
            DessinerCote(new(x0, y0, 0), droite, versLeBasCourants, largeur, hauteur, zone =>
                _interieur(c, zone, Math.Clamp(leve, 0, 1.15), _unite)
            );
        }

        DessinerCote(new(-x0, y0, z0), loin, versLeBasCourants, profondeur, hauteur, zone =>
        {
            c.FillRectangle(plastique, zone);
            c.FillRectangle(OmbreCote, zone);
        });

        DessinerCote(new(x0, y0, -z0), droite, proche, largeur, profondeur, zone =>
        {
            c.FillRectangle(plastique, zone);
            c.FillRectangle(OmbreCouvercle, zone);
        });

        DessinerCote(new(x0, -y0, z0), droite, loin, largeur, profondeur, zone =>
        {
            c.FillRectangle(plastique, zone);
            c.FillRectangle(OmbreCouvercle, zone);
        });

        DessinerCote(new(x0, y0, -z0), proche, versLeBasCourants, profondeur, hauteur, zone =>
        {
            DessinerTranche(c, zone, plastique);
            c.FillRectangle(OmbreTranche, zone);
        });

        DessinerCote(new(-x0, y0, -z0), gauche, versLeBasCourants, largeur, hauteur, zone =>
        {
            if (_retour is null)
            {
                DessinerPageVierge(c, zone);
            }
            else
            {
                c.DrawImage(_retour, zone);
            }

            DessinerReflet(c, zone);
        });

        DessinerCote(new(x0, y0, z0), droite, versLeBasCourants, largeur, hauteur, zone =>
        {
            DessinerDevant(c, zone);

            if (Flat)
            {
                c.DrawRectangle(null, Bord, zone.Deflate(.5));
            }
            else
            {
                DessinerReflet(c, zone);
            }
        });
    }

    void DessinerDevant(DrawingContext dessin, Rect zone)
    {
        if (_motif > 0)
        {
            Decor(dessin, zone);
            return;
        }

        if (_devant is null && _face is not null)
        {
            using (dessin.PushClip(zone))
            {
                _face(dessin, zone);
            }

            return;
        }

        if (_devant is null)
        {
            if (_jeu?.HasCover == true)
            {
                dessin.FillRectangle(new SolidColorBrush(Case.Plastic), zone);
            }
            else
            {
                DessinerPageVierge(dessin, zone);
            }

            return;
        }

        var rapport = _devant.Size.AspectRatio;

        if (Math.Abs(rapport / (zone.Width / zone.Height) - 1) <= .16)
        {
            dessin.DrawImage(_devant, zone);
            return;
        }

        if (_jeu is null) // photo ou affiche : elle remplit la face, sans être déformée
        {
            var taille = _devant.Size;
            Size partie;

            if (rapport > zone.Width / zone.Height)
            {
                partie = new Size(taille.Height * zone.Width / zone.Height, taille.Height);
            }
            else
            {
                partie = new Size(taille.Width, taille.Width * zone.Height / zone.Width);
            }

            dessin.DrawImage(
                _devant,
                new Rect(new Point((taille.Width - partie.Width) / 2, (taille.Height - partie.Height) / 2), partie),
                zone
            );

            return;
        }

        // Faute de jaquette, LaunchBox fournit parfois un logo ou une capture : l'image reste entière.
        DessinerPageVierge(dessin, zone, false);
        double largeurImage = Math.Min(zone.Width, zone.Height * rapport);
        double hauteurImage = largeurImage / rapport;

        dessin.DrawImage(
            _devant,
            new Rect((zone.Width - largeurImage) / 2, (zone.Height - hauteurImage) / 2, largeurImage, hauteurImage)
        );
    }

    /// <summary>Jaquette dessinée pour un jeu sans image.</summary>
    void DessinerPageVierge(DrawingContext dessin, Rect zone, bool texte = true)
    {
        dessin.FillRectangle(
            new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Relative),
                EndPoint = new(.6, 1, RelativeUnit.Relative),
                GradientStops = { new(Color.Parse("#ff7d55"), 0), new(Ambiance.At(.42, .14), 1) },
            },
            zone
        );

        using (dessin.PushClip(zone))
        {
            dessin.DrawEllipse(
                new SolidColorBrush(Color.Parse("#ffc861"), .75),
                null,
                new Point(zone.Width * .86, zone.Height * .1),
                zone.Width * .3,
                zone.Width * .3
            );
        }

        if (!texte)
        {
            return;
        }

        var marge = zone.Width * .11;

        dessin.DrawText(
            Ecrire(_titre, Face, 15 * _unite, Brushes.White, zone.Width - 2 * marge, 5),
            new Point(marge, zone.Height * .12)
        );

        if (_jeu is null)
        {
            return;
        }

        var pied = Ecrire(_jeu.Platform, Petit, 8 * _unite, Brushes.White, zone.Width - 2 * marge, 1);
        dessin.DrawText(pied, new Point(marge, zone.Height * .9 - pied.Height));
    }

    static FormattedText Ecrire(
        string texte,
        Typeface face,
        double taille,
        IBrush couleur,
        double largeur,
        int lignes
    ) =>
        new(texte, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, Math.Max(1, taille), couleur)
        {
            MaxTextWidth = largeur,
            MaxLineCount = lignes,
            Trimming = TextTrimming.CharacterEllipsis,
        };

    void DessinerTranche(DrawingContext dessin, Rect zone, IBrush plastique)
    {
        if (_tranche is not null)
        {
            dessin.DrawImage(_tranche, zone);
            return;
        }

        dessin.FillRectangle(plastique, zone);

        // Le titre se lit de haut en bas, comme sur une vraie tranche.
        var texte = Ecrire(
            _motif > 0 ? "RaxoShare" : _titre,
            Face,
            zone.Width * .6,
            new SolidColorBrush(Case.Ink),
            zone.Height * .84,
            1
        );

        using (dessin.PushClip(zone))
        {
            using (
                dessin.PushTransform(
                    Matrix.CreateRotation(Math.PI / 2)
                        * Matrix.CreateTranslation(
                            zone.Width / 2 + texte.Height / 2,
                            Math.Max(zone.Height * .08, (zone.Height - texte.Width) / 2)
                        )
                )
            )
            {
                dessin.DrawText(texte, default);
            }
        }
    }

    /// <summary>Reflet du plastique : une bande claire qui glisse quand la boîte tourne.</summary>
    void DessinerReflet(DrawingContext dessin, Rect zone)
    {
        var position = .5 + Math.Sin(_lacet.Value * Math.PI / 180) * .9;

        dessin.FillRectangle(
            new LinearGradientBrush
            {
                StartPoint = new(position - .35, 0, RelativeUnit.Relative),
                EndPoint = new(position + .25, .35, RelativeUnit.Relative),
                GradientStops =
                {
                    new(Color.Parse("#00FFFFFF"), 0),
                    new(Color.Parse("#30FFFFFF"), .45),
                    new(Color.Parse("#0CFFFFFF"), .7),
                    new(Color.Parse("#00FFFFFF"), 1),
                },
            },
            zone
        );

        dessin.FillRectangle(Charniere, new Rect(0, 0, 5 * _unite, zone.Height));
        dessin.DrawRectangle(null, Bord, zone.Deflate(.5));
    }

    void Decor(DrawingContext dessin, Rect zone)
    {
        static IBrush B(string hexa) => new SolidColorBrush(Color.Parse(hexa));

        using var decoupe = dessin.PushClip(zone);
        double largeur = zone.Width;
        double hauteur = zone.Height;

        switch (_motif)
        {
            case 1:
                dessin.FillRectangle(B("#ee5c59"), zone);

                dessin.DrawEllipse(
                    B("#ffc861"),
                    null,
                    new Point(largeur / 2, hauteur * 1.12),
                    largeur * .6,
                    largeur * .6
                );

                break;
            case 2:
                dessin.FillRectangle(B("#33326f"), zone);

                foreach (var (facteur, hexa) in new[] { (.42, "#ff7d55"), (.28, "#ffc861"), (.16, "#fff1dc") })
                {
                    dessin.DrawEllipse(
                        B(hexa),
                        null,
                        new Point(largeur / 2, hauteur * .56),
                        largeur * facteur,
                        largeur * facteur
                    );
                }

                break;
            case 3:
                dessin.FillRectangle(B("#2cc3a4"), zone);

                for (var i = 0; i < 6; i++)
                {
                    double angle = Math.PI * (1.04 + i * .165);
                    double angleFin = angle + .26;
                    double loin = 2 * hauteur;
                    var rayon = new StreamGeometry();

                    using (var trace = rayon.Open())
                    {
                        trace.BeginFigure(new(largeur / 2, hauteur), true);
                        trace.LineTo(new(largeur / 2 + loin * Math.Cos(angle), hauteur + loin * Math.Sin(angle)));
                        trace.LineTo(new(largeur / 2 + loin * Math.Cos(angleFin), hauteur + loin * Math.Sin(angleFin)));
                        trace.EndFigure(true);
                    }

                    dessin.DrawGeometry(B("#1fa08a"), null, rayon);
                }

                break;
            default:
                dessin.FillRectangle(B("#ffc861"), zone);

                dessin.DrawGeometry(
                    B("#ff7d55"),
                    null,
                    Geometry.Parse(string.Create(CultureInfo.InvariantCulture, $"M{largeur} 0V{hauteur}H0z"))
                );

                dessin.DrawGeometry(
                    B("#e2476a"),
                    null,
                    Geometry.Parse(
                        string.Create(CultureInfo.InvariantCulture, $"M0 0H{largeur}L{largeur / 2} {hauteur / 2}z")
                    )
                );

                break;
        }

        dessin.DrawText(
            Ecrire("Raxo", Face, 17 * _unite, Brushes.White, largeur, 1),
            new Point(largeur * .1, hauteur * .05)
        );
    }
}
