using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace RaxoShare.LauncherClient;

/// <summary>
/// Bande de pellicule pliée en accordéon. Toutes les vues partagent le même point de fuite : leurs bords se rejoignent.
/// </summary>
sealed class BandePellicule : Panel
{
    const double LargeurCadre = 268;
    const double HauteurCadre = 225;
    const double Repli = 17 * Math.PI / 180;
    const double Oeil = 1700;
    const double Bobine = 74;
    const double Dessus = 26;

    static readonly double Etape = LargeurCadre * Math.Cos(Repli);
    readonly List<Frame> _images = [];
    readonly Spool _bobine = new();
    readonly bool _repliable;
    int _colonnes = 1;

    /// <param name="repliable">Plusieurs bandes sur la largeur de la page ; sinon une seule.</param>
    public BandePellicule(
        IEnumerable<(Task<Bitmap?> Picture, string Name, Action? Click)> images,
        bool repliable = true
    )
    {
        _repliable = repliable;
        Children.Add(_bobine);

        foreach (var (image, nom, auClic) in images)
        {
            var cadre = new Frame(image, nom, auClic, _images.Count + 1);
            _images.Add(cadre);
            Children.Add(cadre);
        }
    }

    public static double WidthOf(int images) => Bobine + images * Etape + 20;

    static readonly double HauteurRangee = HauteurCadre + 2 * Dessus;

    protected override Size MeasureOverride(Size available)
    {
        if (_repliable && !double.IsInfinity(available.Width))
        {
            _colonnes = Math.Max(1, (int)((available.Width - Bobine - 20) / Etape));
        }
        else
        {
            _colonnes = Math.Max(1, _images.Count);
        }

        foreach (var controle in Children)
        {
            controle.Measure(new(LargeurCadre, HauteurRangee));
        }

        var rangees = (_images.Count + _colonnes - 1) / _colonnes;

        return new(
            _repliable && !double.IsInfinity(available.Width) ? available.Width : WidthOf(_images.Count),
            rangees * HauteurRangee
        );
    }

    protected override Size ArrangeOverride(Size final)
    {
        _bobine.Rows = (_images.Count + _colonnes - 1) / _colonnes;
        _bobine.Arrange(new(0, 0, Bobine, final.Height));

        for (var i = 0; i < _images.Count; i++)
        {
            var rangee = i / _colonnes;
            var colonne = i % _colonnes;
            var x = Bobine - 6 + colonne * Etape;
            _images[i].Place(colonne % 2 == 0 ? Repli : -Repli, Bobine + _colonnes * Etape / 2 - x);
            _images[i].Arrange(new(x, rangee * HauteurRangee, Etape, HauteurRangee));
        }

        return final;
    }

    /// <summary>Cartouches d'où sortent les bandes.</summary>
    sealed class Spool : Control
    {
        public int Rows
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    InvalidateVisual();
                }
            }
        }

        public Spool() => ZIndex = 5;

        static readonly IBrush Metal = Across("#17151b", "#6d6a78", "#17151b");
        static readonly IBrush Peinture = Across("#8f3a12", "#ffb45e", "#7d300d");

        static IBrush Across(string premiere, string deuxieme, string troisieme) =>
            new LinearGradientBrush
            {
                StartPoint = new(0, 0, RelativeUnit.Relative),
                EndPoint = new(1, 0, RelativeUnit.Relative),
                GradientStops =
                {
                    new(Color.Parse(premiere), 0),
                    new(Color.Parse(deuxieme), .4),
                    new(Color.Parse(troisieme), 1),
                },
            }.ToImmutable();

        public override void Render(DrawingContext c)
        {
            for (var i = 0; i < Rows; i++)
            {
                double y = i * HauteurRangee + Dessus - 8;
                double hauteur = HauteurCadre + 16;
                double largeur = Bobine - 4;
                c.DrawEllipse(Metal, null, new Rect(0, y + hauteur - 18, largeur, 24));
                c.DrawRectangle(Peinture, null, new Rect(0, y + 4, largeur, hauteur - 8), 7, 7);
                c.DrawEllipse(Metal, null, new Rect(0, y - 8, largeur, 24));
                c.DrawEllipse(Ui.Deep, null, new Rect(largeur / 2 - 9, y - 1, 18, 9));

                var texte = new FormattedText(
                    "RaxoShare",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(Ui.Display, FontStyle.Normal, FontWeight.SemiBold),
                    23,
                    Encre
                );

                using (
                    c.PushTransform(
                        Matrix.CreateRotation(Math.PI / 2)
                            * Matrix.CreateTranslation(largeur / 2 + texte.Height / 2, y + (hauteur - texte.Width) / 2)
                    )
                )
                {
                    c.DrawText(texte, default);
                }
            }
        }

        static readonly IBrush Encre = Ui.Hex("#2b0d04");
    }

    sealed class Frame : Button
    {
        protected override Type StyleKeyOverride => typeof(Button);
        readonly Picture _vue;

        public Frame(Task<Bitmap?> image, string nom, Action? auClic, int numero)
        {
            _vue = new(image, numero);
            Content = _vue;
            Padding = default;
            Focusable = auClic is not null;
            IsHitTestVisible = auClic is not null;
            Classes.Add("jeu");
            Cursor = new Cursor(StandardCursorType.Hand);
            Avalonia.Automation.AutomationProperties.SetName(this, nom);
            ToolTip.SetTip(this, nom);

            if (auClic is not null)
            {
                Click += (_, _) => auClic();
            }

            PointerEntered += (_, _) => Soulever(true);
            PointerExited += (_, _) => Soulever(false);

            GotFocus += (_, _) =>
            {
                if (Classes.Contains(":focus-visible"))
                {
                    Soulever(true);
                }
            };

            LostFocus += (_, _) => Soulever(false);
        }

        void Soulever(bool actif)
        {
            ZIndex = actif ? 3 : 0;
            _vue.Raise(actif);
        }

        public void Place(double repli, double axe) => _vue.Place(repli, axe);
    }

    sealed class Picture : Control
    {
        static readonly IBrush Base = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative),
            EndPoint = new(1, 0, RelativeUnit.Relative),
            GradientStops =
            {
                new(Color.Parse("#3a1d10"), 0),
                new(Color.Parse("#22110b"), .2),
                new(Color.Parse("#22110b"), .8),
                new(Color.Parse("#3a1d10"), 1),
            },
        }.ToImmutable();

        static readonly IBrush Trou = Ui.Hex("#ffe9cf");
        static readonly IBrush Empty = Ui.Hex("#0c0705");
        static readonly IBrush Ambre = Ui.Hex("#ffb45e");
        static readonly IBrush Ombre = Ui.Hex("#40000000");

        static readonly Typeface ChasseFixe = new("Consolas", FontStyle.Normal, FontWeight.Bold);
        readonly int _numero;
        readonly Stopwatch _horloge = new();
        Bitmap? _image;

        double _repli;
        double _axe;
        double _leve;
        double _cible;
        double _dernier;

        bool _enCours;

        public Picture(Task<Bitmap?> image, int numero)
        {
            _numero = numero;
            Width = Etape;
            Height = HauteurRangee;
            RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);
            Charger(image);
        }

        async void Charger(Task<Bitmap?> tache)
        {
            _image = await tache;
            InvalidateVisual();
        }

        public void Place(double repli, double axe)
        {
            if ((_repli, _axe) != (repli, axe))
            {
                _repli = repli;
                _axe = axe;
                InvalidateVisual();
            }
        }

        /// <summary>La vue survolée se déplie et vient en avant.</summary>
        public void Raise(bool actif)
        {
            _cible = actif ? 1 : 0;

            if (!FonctionsWindows.Animations)
            {
                _leve = _cible;
                InvalidateVisual();
                return;
            }

            if (_enCours)
            {
                return;
            }

            _enCours = true;
            _dernier = 0;
            _horloge.Restart();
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
                _leve += (_cible - _leve) * (1 - Math.Exp(-(maintenant - _dernier) * 12));
                _dernier = maintenant;

                if (Math.Abs(_cible - _leve) < .004)
                {
                    _leve = _cible;
                }

                InvalidateVisual();

                if (_leve != _cible)
                {
                    Avancer();
                }
                else
                {
                    _enCours = false;
                }
            });
        }

        public override void Render(DrawingContext c)
        {
            c.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            double angle = _repli * (1 - _leve);
            double cosinus = Math.Cos(angle);
            double sinus = Math.Sin(angle);
            double cx = _axe;
            double cy = HauteurRangee / 2;
            double z0 = 70 * _leve;
            // Plan de la vue : origine en haut à gauche, axe horizontal incliné, axe vertical droit.
            double ox = Etape / 2 - cx - LargeurCadre / 2 * cosinus;
            double oy = -HauteurCadre / 2;
            double oz = z0 + LargeurCadre / 2 * sinus;
            double ax = cosinus;
            double az = -sinus;

            var matrice = new Matrix(
                (Oeil * ax - cx * az) / Oeil,
                -cy * az / Oeil,
                -az / Oeil,
                0,
                1,
                0,
                (Oeil * ox + cx * (Oeil - oz)) / Oeil,
                (Oeil * oy + cy * (Oeil - oz)) / Oeil,
                (Oeil - oz) / Oeil
            );

            using var transformation = c.PushTransform(matrice);
            var zone = new Rect(0, 0, LargeurCadre, HauteurCadre);
            c.FillRectangle(Base, zone);

            for (var i = 0; i < 8; i++)
            {
                var x = LargeurCadre / 8 * (i + .5) - 8;
                c.DrawRectangle(Trou, null, new Rect(x, 8, 16, 12), 3, 3);
                c.DrawRectangle(Trou, null, new Rect(x, HauteurCadre - 20, 16, 12), 3, 3);
            }

            var vue = new Rect(9, 29, LargeurCadre - 18, HauteurCadre - 58);
            c.DrawRectangle(Empty, null, vue, 4, 4);

            if (_image is { } image)
            {
                var echelle = Math.Max(vue.Width / image.Size.Width, vue.Height / image.Size.Height);
                var taille = vue.Size / echelle;

                using (c.PushClip(new RoundedRect(vue, 4)))
                {
                    c.DrawImage(
                        image,
                        new Rect(
                            new Point((image.Size.Width - taille.Width) / 2, (image.Size.Height - taille.Height) / 2),
                            taille
                        ),
                        vue
                    );
                }
            }

            c.DrawText(
                new FormattedText(
                    $"RAXO 400   {_numero}",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    ChasseFixe,
                    8.5,
                    Ambre
                ),
                new Point(16, HauteurCadre - 29)
            );

            // Le pli qui s'éloigne reçoit moins de lumière.
            if (angle < 0)
            {
                c.FillRectangle(Ombre, zone);
            }
        }
    }
}
