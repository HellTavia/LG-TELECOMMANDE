using System;
using System.Drawing;
using System.Windows.Forms;

namespace TelecommandeLG
{
    /// <summary>Couleurs, tailles et éléments communs à tous les écrans.</summary>
    static class Ui
    {
        public static readonly Color FOND = Color.FromArgb(0x14, 0x17, 0x1E);
        public static readonly Color GRIS = Color.FromArgb(0x34, 0x3A, 0x47);
        public static readonly Color CLAIR = Color.FromArgb(0xB9, 0xC1, 0xD0);
        public static readonly Color BLEU = Color.FromArgb(0x26, 0x5C, 0xAA);
        public static readonly Color VERT = Color.FromArgb(0x24, 0x6E, 0x42);
        public static readonly Color ROUGE = Color.FromArgb(0xA8, 0x26, 0x30);
        public static readonly Color CONNECTE = Color.FromArgb(0x7F, 0xD6, 0xA0);
        public static readonly Color PAVE = Color.FromArgb(0x22, 0x27, 0x32);
        public static readonly Color JAUNE = Color.FromArgb(0xE8, 0xBE, 0x28);

        public static readonly Font NORMAL = new Font("Segoe UI", 10);
        public static readonly Font TITRE = new Font("Segoe UI", 13);

        static readonly float echelle = Echelle();

        static float Echelle()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
        }

        /// <summary>Taille adaptée au zoom d'affichage de Windows (125 %, 150 %…).</summary>
        public static int D(int v)
        {
            return (int)Math.Round(v * echelle);
        }

        public static Label Texte(string s, Font police, Color couleur)
        {
            Label l = new Label();
            l.Text = s;
            l.Font = police;
            l.ForeColor = couleur;
            l.AutoSize = true;
            l.UseMnemonic = false;
            l.Margin = new Padding(D(4), D(8), D(4), D(4));
            return l;
        }

        public static TextBox Champ(string nom, bool secret)
        {
            TextBox t = new TextBox();
            t.AccessibleName = nom;
            t.Font = TITRE;
            t.BackColor = PAVE;
            t.ForeColor = Color.White;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.UseSystemPasswordChar = secret;
            t.Dock = DockStyle.Fill;
            t.Margin = new Padding(D(4));
            return t;
        }

        /// <summary>Une ligne d'éléments de même largeur ; null laisse un trou.</summary>
        public static TableLayoutPanel Rang(int hauteur, params Control[] elements)
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.ColumnCount = elements.Length;
            t.RowCount = 1;
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.Height = D(hauteur);
            t.Dock = DockStyle.Fill;
            t.Margin = Padding.Empty;
            for (int i = 0; i < elements.Length; i++)
            {
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / elements.Length));
                if (elements[i] != null) t.Controls.Add(elements[i], i, 0);
            }
            return t;
        }

        /// <summary>Une colonne qui défile si la fenêtre est trop petite.</summary>
        public static TableLayoutPanel Colonne()
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.ColumnCount = 1;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.Dock = DockStyle.Fill;
            t.AutoScroll = true;
            t.BackColor = FOND;
            t.Padding = new Padding(D(4));
            return t;
        }

        public static void Ajouter(TableLayoutPanel colonne, Control c)
        {
            // La dernière ligne, vide, prend la place qui reste.
            int rang = Math.Max(0, colonne.RowStyles.Count - 1);
            if (rang < colonne.RowStyles.Count) colonne.RowStyles.RemoveAt(rang);
            colonne.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            colonne.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            colonne.RowCount = rang + 2;
            colonne.Controls.Add(c, 0, rang);
        }
    }

    /// <summary>Bouton plat. Un bouton « direct » ne prend pas le clavier, qui reste à la télé.</summary>
    class Bouton : Button
    {
        readonly Timer repetition;
        bool repete;

        public Bouton(string texte, Color couleur, Action action, bool direct, bool repeter)
        {
            Text = texte;
            Font = Ui.NORMAL;
            BackColor = couleur;
            ForeColor = couleur == Ui.JAUNE ? Color.Black : Color.White;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            FlatAppearance.MouseOverBackColor = ControlPaint.Light(couleur, 0.3f);
            UseMnemonic = false;
            AutoEllipsis = true;
            Dock = DockStyle.Fill;
            Margin = new Padding(Ui.D(3));
            if (direct)
            {
                SetStyle(ControlStyles.Selectable, false);
                TabStop = false;
            }
            Click += delegate
            {
                // La touche gardée appuyée a déjà été envoyée.
                if (!repete) action();
                repete = false;
            };
            if (!repeter) return;
            repetition = new Timer();
            repetition.Tick += delegate
            {
                repetition.Interval = 160;
                repete = true;
                action();
            };
            MouseDown += delegate(object o, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                repete = false;
                repetition.Interval = 400;
                repetition.Start();
            };
            MouseUp += delegate { repetition.Stop(); };
            MouseLeave += delegate { repetition.Stop(); };
            MouseCaptureChanged += delegate { repetition.Stop(); };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && repetition != null) repetition.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Contrôle sans dessin ni action, qui accepte seulement d'avoir le clavier.</summary>
    class Neutre : Control
    {
        public Neutre()
        {
            SetStyle(ControlStyles.Selectable, true);
            Size = new Size(1, 1);
            TabStop = false;
            AccessibleName = "Télécommande";
        }
    }
}
