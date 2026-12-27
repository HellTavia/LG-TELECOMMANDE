using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace TelecommandeLG
{
    /// <summary>La télécommande à gauche ; Mes applis, Clavier et Réglages à droite.</summary>
    class Fenetre : Form
    {
        const string INACTIF = "Renouvellement automatique inactif";

        /// <summary>Touches du clavier du PC, quand le curseur n'est pas dans un champ de texte.</summary>
        static readonly Dictionary<Keys, string> CLAVIER = new Dictionary<Keys, string>
        {
            { Keys.Up, "UP" }, { Keys.Down, "DOWN" }, { Keys.Left, "LEFT" }, { Keys.Right, "RIGHT" },
            { Keys.Enter, "ENTER" }, { Keys.Back, "BACK" }, { Keys.Escape, "EXIT" }, { Keys.Home, "HOME" },
            { Keys.PageUp, "CHANNELUP" }, { Keys.PageDown, "CHANNELDOWN" }, { Keys.M, "MUTE" },
            { Keys.Add, "VOLUMEUP" }, { Keys.Oemplus, "VOLUMEUP" },
            { Keys.Subtract, "VOLUMEDOWN" }, { Keys.OemMinus, "VOLUMEDOWN" }
        };

        readonly Reglages r;
        readonly Tele tv;
        readonly Label etat = Ui.Texte("", Ui.TITRE, Ui.CLAIR);
        readonly Label info = Ui.Texte("", Ui.NORMAL, Ui.CLAIR);
        readonly Label dev = Ui.Texte("", Ui.NORMAL, Color.White);
        readonly TableLayoutPanel pageApplis = Ui.Colonne();
        /// <summary>Case invisible qui garde le clavier quand rien d'autre n'est choisi.</summary>
        readonly Neutre neutre = new Neutre();
        readonly List<Control> pages = new List<Control>();
        readonly List<Bouton> onglets = new List<Bouton>();
        readonly TextBox champIp = Ui.Champ("Adresse de la télé", false);
        readonly TextBox champMac = Ui.Champ("Adresse MAC de la télé", false);
        readonly System.Windows.Forms.Timer effacerInfo = new System.Windows.Forms.Timer();

        /// <summary>Dernière liste donnée par la télé, gardée pour l'afficher avant la connexion.</summary>
        List<Appli> applis;

        public Fenetre(Reglages reglages)
        {
            r = reglages;
            tv = new Tele(r);
            applis = r.Applis("applis");

            Text = "Télécommande LG";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            BackColor = Ui.FOND;
            Font = Ui.NORMAL;
            AutoScaleMode = AutoScaleMode.None;
            Rectangle ecran = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(Ui.D(860), ecran.Width), Math.Min(Ui.D(760), ecran.Height));
            MinimumSize = new Size(Math.Min(Ui.D(720), ecran.Width), Math.Min(Ui.D(560), ecran.Height));
            StartPosition = FormStartPosition.CenterScreen;

            TableLayoutPanel racine = new TableLayoutPanel();
            racine.Dock = DockStyle.Fill;
            racine.ColumnCount = 2;
            racine.RowCount = 2;
            racine.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.D(370)));
            racine.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            racine.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.D(48)));
            racine.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            racine.Padding = new Padding(Ui.D(6));
            Controls.Add(neutre);
            Controls.Add(racine);

            etat.AutoSize = false;
            etat.AutoEllipsis = true;
            etat.Dock = DockStyle.Fill;
            etat.TextAlign = ContentAlignment.MiddleLeft;
            Bouton reconnecter = Normal("Reconnecter", Ui.GRIS, tv.Connecter);
            TableLayoutPanel haut = Ui.Rang(48, etat, reconnecter);
            haut.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100);
            haut.ColumnStyles[1] = new ColumnStyle(SizeType.Absolute, Ui.D(140));
            racine.Controls.Add(haut, 0, 0);
            racine.SetColumnSpan(haut, 2);
            racine.Controls.Add(PageTouches(), 0, 1);
            racine.Controls.Add(Onglets(), 1, 1);

            tv.Etat += ChangerEtat;
            tv.Applis += delegate(List<Appli> liste)
            {
                applis = liste;
                r.Applis("applis", liste);
                DessinerApplis();
            };
            effacerInfo.Interval = 5000;
            effacerInfo.Tick += delegate { Informer(""); };

            DessinerApplis();
            Aller(r["ip"].Length == 0 ? 2 : 0);
        }

        // ---- Briques

        /// <summary>Après un clic, le clavier revient à la télé : Entrée doit faire OK, pas recliquer.</summary>
        Bouton Normal(string texte, Color couleur, Action action)
        {
            Bouton b = new Bouton(texte, couleur, action, false, false);
            b.MouseUp += delegate { ActiveControl = neutre; };
            return b;
        }

        static Bouton Direct(string texte, Color couleur, Action action)
        {
            return new Bouton(texte, couleur, action, true, false);
        }

        Bouton Touche(string texte, string nom, string description)
        {
            bool repeter = nom == "UP" || nom == "DOWN" || nom == "LEFT" || nom == "RIGHT"
                || nom.StartsWith("VOLUME") || nom.StartsWith("CHANNEL");
            Bouton b = new Bouton(texte, nom == "ENTER" ? Ui.BLEU : Ui.GRIS,
                delegate { tv.Touche(nom); }, true, repeter);
            if (description != null) b.AccessibleName = description;
            return b;
        }

        void Informer(string s)
        {
            effacerInfo.Stop();
            info.Text = s;
            if (s.Length > 0) effacerInfo.Start();
        }

        bool Confirmer(string question)
        {
            return MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question)
                == DialogResult.Yes;
        }

        // ---- Télécommande

        Control PageTouches()
        {
            TableLayoutPanel c = Ui.Colonne();
            Action<int, Control[]> rang = delegate(int h, Control[] e) { Ui.Ajouter(c, Ui.Rang(h, e)); };
            rang(46, new Control[] {
                Direct("Allumer", Ui.VERT, Allumer),
                Direct("My Apps", Ui.BLEU, delegate { tv.Touche("MYAPPS"); }),
                Direct("Éteindre", Ui.ROUGE, delegate { if (Confirmer("Éteindre la télé ?")) tv.Touche("POWER"); }) });
            rang(46, new Control[] { Touche("Vol +", "VOLUMEUP", "Monter le son"), Touche("Muet", "MUTE", null),
                Touche("Ch +", "CHANNELUP", "Chaîne suivante") });
            rang(46, new Control[] { Touche("Vol −", "VOLUMEDOWN", "Baisser le son"),
                Direct("Guide", Ui.GRIS, delegate { tv.Lancer("com.webos.app.tvguide"); }),
                Touche("Ch −", "CHANNELDOWN", "Chaîne précédente") });
            rang(54, new Control[] { Touche("Accueil", "HOME", null), Touche("▲", "UP", "Haut"),
                Touche("Réglages", "MENU", "Réglages de la télé") });
            rang(54, new Control[] { Touche("◄", "LEFT", "Gauche"), Touche("OK", "ENTER", null),
                Touche("►", "RIGHT", "Droite") });
            rang(54, new Control[] { Touche("Retour", "BACK", null), Touche("▼", "DOWN", "Bas"),
                Touche("Quitter", "EXIT", null) });
            rang(42, new Control[] {
                Direct("Rouge", Color.FromArgb(0xBE, 0x28, 0x30), delegate { tv.Touche("RED"); }),
                Direct("Vert", Color.FromArgb(0x1E, 0x7D, 0x42), delegate { tv.Touche("GREEN"); }),
                Direct("Jaune", Ui.JAUNE, delegate { tv.Touche("YELLOW"); }),
                Direct("Bleu", Color.FromArgb(0x28, 0x5A, 0xBE), delegate { tv.Touche("BLUE"); }) });
            rang(42, new Control[] { Touche("«", "REWIND", "Retour rapide"), Touche("Lire", "PLAY", null),
                Touche("Pause", "PAUSE", null), Touche("Stop", "STOP", null),
                Touche("»", "FASTFORWARD", "Avance rapide") });
            for (int i = 1; i < 10; i += 3)
            {
                rang(44, new Control[] { Touche("" + i, "" + i, null), Touche("" + (i + 1), "" + (i + 1), null),
                    Touche("" + (i + 2), "" + (i + 2), null) });
            }
            rang(44, new Control[] { Touche("Liste", "LIST", "Liste des chaînes"), Touche("0", "0", null),
                Touche("3D", "3D_MODE", null) });
            rang(44, new Control[] { Touche("Infos", "INFO", null), Touche("Sous-titres", "CC", null),
                Touche("Menu rapide", "QMENU", null) });
            return c;
        }

        void Allumer()
        {
            if (r["mac"].Length == 0)
            {
                Informer("Indique l'adresse MAC de la télé dans Réglages pour pouvoir l'allumer.");
                return;
            }
            tv.Allumer();
            if (tv.Pret) return;
            Informer("Réveil envoyé, connexion dans 12 secondes.");
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 12000;
            t.Tick += delegate
            {
                t.Dispose();
                if (!tv.Pret) tv.Connecter();
            };
            t.Start();
        }

        /// <summary>Le clavier du PC pilote la télé, sauf dans un champ de texte.</summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys touche)
        {
            if (ActiveControl is TextBox)
            {
                if (touche != Keys.Escape) return base.ProcessCmdKey(ref msg, touche);
                ActiveControl = neutre;
                return true;
            }
            // Un bouton choisi avec Tab garde sa touche Entrée.
            if (touche == Keys.Enter && ActiveControl is Bouton) return base.ProcessCmdKey(ref msg, touche);
            Keys code = touche & Keys.KeyCode;
            string nom = null;
            if ((touche & ~Keys.Shift & Keys.Modifiers) == 0)
            {
                if (code >= Keys.D0 && code <= Keys.D9) nom = "" + (code - Keys.D0);
                else if (code >= Keys.NumPad0 && code <= Keys.NumPad9) nom = "" + (code - Keys.NumPad0);
                else CLAVIER.TryGetValue(code, out nom);
            }
            if (nom == null || !tv.Pret) return base.ProcessCmdKey(ref msg, touche);
            tv.Touche(nom);
            return true;
        }

        // ---- Onglets

        Control Onglets()
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 1;
            t.RowCount = 3;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.D(48)));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.D(48)));
            string[] noms = { "Mes applis", "Clavier", "Réglages" };
            for (int i = 0; i < noms.Length; i++)
            {
                int page = i;
                onglets.Add(Normal(noms[i], Ui.FOND, delegate { Aller(page); }));
            }
            t.Controls.Add(Ui.Rang(48, onglets.ToArray()), 0, 0);
            Panel zone = new Panel();
            zone.Dock = DockStyle.Fill;
            pages.Add(pageApplis);
            pages.Add(PageClavier());
            pages.Add(PageReglages());
            foreach (Control p in pages) zone.Controls.Add(p);
            t.Controls.Add(zone, 0, 1);
            info.AutoSize = false;
            info.Dock = DockStyle.Fill;
            t.Controls.Add(info, 0, 2);
            return t;
        }

        void Aller(int page)
        {
            for (int i = 0; i < pages.Count; i++)
            {
                pages[i].Visible = i == page;
                onglets[i].BackColor = i == page ? Ui.GRIS : Ui.FOND;
            }
        }

        // ---- Mes applis

        void DessinerApplis()
        {
            // Les épinglées absentes de cette télé sont gardées en réglage, mais pas affichées.
            List<Appli> haut = new List<Appli>();
            foreach (Appli e in r.Applis("epinglees"))
            {
                Appli a = applis.Find(delegate(Appli x) { return x.Id == e.Id; });
                if (a != null) haut.Add(a);
            }
            List<Appli> autres = applis.FindAll(delegate(Appli x) { return !haut.Contains(x); });

            pageApplis.SuspendLayout();
            while (pageApplis.Controls.Count > 0) pageApplis.Controls[0].Dispose();
            pageApplis.RowStyles.Clear();
            Ui.Ajouter(pageApplis, Ui.Texte(applis.Count == 0
                ? "Connecte la télé : ses applis s'afficheront ici."
                : "Clic droit sur une appli pour l'épingler en haut.", Ui.NORMAL, Ui.CLAIR));
            if (haut.Count > 0)
            {
                Ui.Ajouter(pageApplis, Ui.Texte("Épinglées", Ui.TITRE, Color.White));
                Grille(haut, true);
                if (autres.Count > 0) Ui.Ajouter(pageApplis, Ui.Texte("Toutes les autres", Ui.TITRE, Color.White));
            }
            Grille(autres, false);
            pageApplis.ResumeLayout();
        }

        void Grille(List<Appli> liste, bool epinglees)
        {
            for (int i = 0; i < liste.Count; i += 2)
            {
                Control[] paire = new Control[2];
                for (int j = 0; j < 2 && i + j < liste.Count; j++)
                {
                    Appli a = liste[i + j];
                    paire[j] = Normal(a.Nom, epinglees ? Ui.BLEU : Ui.GRIS, delegate { tv.Lancer(a.Id); });
                    paire[j].ContextMenuStrip = MenuAppli(a, epinglees);
                }
                Ui.Ajouter(pageApplis, Ui.Rang(50, paire));
            }
        }

        ContextMenuStrip MenuAppli(Appli a, bool epinglee)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            if (!epinglee)
            {
                m.Items.Add("Épingler en haut", null, delegate { Epingler(a, 0); });
                return m;
            }
            m.Items.Add("Avancer", null, delegate { Epingler(a, -1); });
            m.Items.Add("Reculer", null, delegate { Epingler(a, 1); });
            m.Items.Add("Ne plus épingler", null, delegate { Epingler(a, 2); });
            return m;
        }

        /// <param name="action">0 : épingler ; -1 : avancer ; 1 : reculer ; 2 : retirer</param>
        void Epingler(Appli a, int action)
        {
            List<Appli> liste = r.Applis("epinglees");
            int i = liste.FindIndex(delegate(Appli x) { return x.Id == a.Id; });
            if (i >= 0) liste.RemoveAt(i);
            if (action == 0) liste.Add(a);
            else if (action != 2) liste.Insert(Math.Max(0, Math.Min(liste.Count, i + action)), a);
            r.Applis("epinglees", liste);
            // Après la fermeture du menu, qui appartient à un bouton que l'on va supprimer.
            BeginInvoke(new Action(DessinerApplis));
        }

        // ---- Clavier

        Control LigneTexte(string nom, bool secret)
        {
            TextBox t = Ui.Champ(nom, secret);
            Action envoyer = delegate
            {
                if (t.Text.Length == 0) return;
                tv.Texte(t.Text, delegate
                {
                    t.Clear();
                    Informer("Texte envoyé à la télé.");
                });
            };
            t.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                envoyer();
            };
            TableLayoutPanel l = Ui.Rang(44, t, Normal("Envoyer", Ui.BLEU, envoyer));
            l.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100);
            l.ColumnStyles[1] = new ColumnStyle(SizeType.Absolute, Ui.D(110));
            return l;
        }

        Control PageClavier()
        {
            TableLayoutPanel c = Ui.Colonne();
            Ui.Ajouter(c, Ui.Texte("Sélectionne d'abord le champ sur la télé, puis envoie ton texte.",
                Ui.NORMAL, Ui.CLAIR));
            Ui.Ajouter(c, Ui.Texte("Texte", Ui.NORMAL, Color.White));
            Ui.Ajouter(c, LigneTexte("Texte", false));
            Ui.Ajouter(c, Ui.Texte("Mot de passe", Ui.NORMAL, Color.White));
            Ui.Ajouter(c, LigneTexte("Mot de passe", true));
            Ui.Ajouter(c, Ui.Rang(46,
                Normal("Effacer 1", Ui.GRIS, delegate { tv.Effacer(1); }),
                Normal("Effacer tout", Ui.GRIS, delegate { tv.Effacer(100); }),
                Normal("Valider", Ui.GRIS, tv.Entree)));
            Label pave = Ui.Texte("Pavé tactile\n\nGlisse en gardant le bouton appuyé : pointeur\n"
                + "Clic : clic · Molette : défiler", Ui.NORMAL, Ui.CLAIR);
            pave.AutoSize = false;
            pave.Dock = DockStyle.Fill;
            pave.TextAlign = ContentAlignment.MiddleCenter;
            pave.BackColor = Ui.PAVE;
            pave.Height = Ui.D(260);
            BrancherPave(pave);
            Ui.Ajouter(c, pave);
            return c;
        }

        void BrancherPave(Control pave)
        {
            Point depart = Point.Empty;
            bool glisse = false;
            int dernier = 0;
            pave.MouseDown += delegate(object o, MouseEventArgs e)
            {
                ActiveControl = neutre;
                depart = e.Location;
                glisse = false;
            };
            pave.MouseMove += delegate(object o, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                int dx = e.X - depart.X;
                int dy = e.Y - depart.Y;
                if (Math.Abs(dx) + Math.Abs(dy) < (glisse ? 1 : 5)) return;
                if (Environment.TickCount - dernier < 25) return;
                glisse = true;
                dernier = Environment.TickCount;
                depart = e.Location;
                if (tv.Pret) tv.Bouger(dx * 3, dy * 3);
            };
            pave.MouseUp += delegate(object o, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && !glisse) tv.Clic();
            };
            // Selon le réglage de Windows, la molette va au contrôle survolé ou à celui qui a le clavier.
            MouseEventHandler molette = delegate(object o, MouseEventArgs e)
            {
                HandledMouseEventArgs h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;
                if (tv.Pret && pave.Visible) tv.Defiler(Math.Sign(e.Delta) * 10);
            };
            pave.MouseWheel += molette;
            neutre.MouseWheel += molette;
        }

        // ---- Réglages

        Control PageReglages()
        {
            TableLayoutPanel c = Ui.Colonne();
            champIp.Text = r["ip"];
            champMac.Text = r["mac"];
            Ui.Ajouter(c, Ui.Texte("Connexion", Ui.TITRE, Color.White));
            Ui.Ajouter(c, Ui.Texte("Adresse de la télé, par exemple 192.168.1.20", Ui.NORMAL, Ui.CLAIR));
            Ui.Ajouter(c, champIp);
            Ui.Ajouter(c, Ui.Texte("Adresse MAC, pour allumer la télé (facultatif)", Ui.NORMAL, Ui.CLAIR));
            Ui.Ajouter(c, champMac);
            Ui.Ajouter(c, Ui.Rang(46, Normal("Connecter", Ui.BLEU, ConnecterChamps),
                Normal("Rechercher", Ui.GRIS, delegate
                {
                    Informer("Recherche sur le réseau…");
                    tv.Chercher(Choisir);
                })));
            Ui.Ajouter(c, Ui.Rang(46, Normal("Oublier cette télé", Ui.GRIS, Oublier)));

            Ui.Ajouter(c, Ui.Texte("Mode développeur", Ui.TITRE, Color.White));
            Label aide = Ui.Texte("Avec le jeton de session de la télé, l'appli prolonge les 1000 h chaque jour "
                + "auprès de LG, même quand elle est fermée.", Ui.NORMAL, Ui.CLAIR);
            aide.MaximumSize = new Size(Ui.D(330), 0);
            Ui.Ajouter(c, aide);
            TextBox jeton = Ui.Champ("Jeton de session", true);
            Ui.Ajouter(c, jeton);
            Ui.Ajouter(c, Ui.Rang(46, Normal("Activer", Ui.BLEU, delegate { Activer(jeton); }),
                Normal("Désactiver", Ui.GRIS, delegate
                {
                    ModeDev.Programmer(r, false);
                    r["jeton"] = null;
                    r["renouvellement"] = null;
                    AfficherDev();
                })));
            dev.MaximumSize = new Size(Ui.D(330), 0);
            AfficherDev();
            Ui.Ajouter(c, dev);
            Ui.Ajouter(c, Ui.Rang(46, Normal("Ouvrir Developer Mode sur la télé", Ui.GRIS,
                delegate { tv.Lancer("com.palmdts.devmode"); })));
            return c;
        }

        void AfficherDev()
        {
            dev.Text = r["renouvellement"].Length > 0 ? r["renouvellement"] : INACTIF;
        }

        void ConnecterChamps()
        {
            string ip = champIp.Text.Trim();
            string mac = Regex.Replace(champMac.Text, @"[:\-\s]", "").ToUpperInvariant();
            IPAddress lue;
            if (!Regex.IsMatch(ip, @"^(\d{1,3}\.){3}\d{1,3}$") || !IPAddress.TryParse(ip, out lue))
            {
                Informer("Adresse invalide, par exemple 192.168.1.20");
            }
            else if (!Regex.IsMatch(mac, "^([0-9A-F]{12})?$"))
            {
                Informer("Adresse MAC invalide, par exemple AA:BB:CC:DD:EE:FF");
            }
            else
            {
                r["ip"] = ip;
                r["mac"] = mac;
                tv.Connecter();
            }
        }

        void Choisir(List<string> trouvees)
        {
            if (trouvees.Count == 0)
            {
                Informer("Aucune télé trouvée. Est-elle allumée et sur le même réseau ?");
                return;
            }
            Informer("");
            using (Form f = new Form())
            {
                f.Text = "Choisis la télé";
                f.BackColor = Ui.FOND;
                f.ClientSize = new Size(Ui.D(300), Ui.D(20 + 50 * Math.Min(8, trouvees.Count)));
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.MinimizeBox = false;
                f.MaximizeBox = false;
                f.StartPosition = FormStartPosition.CenterParent;
                TableLayoutPanel c = Ui.Colonne();
                foreach (string ip in trouvees)
                {
                    string choix = ip;
                    Ui.Ajouter(c, Ui.Rang(50, Normal(ip, Ui.GRIS, delegate
                    {
                        champIp.Text = choix;
                        f.DialogResult = DialogResult.OK;
                    })));
                }
                f.Controls.Add(c);
                if (f.ShowDialog(this) == DialogResult.OK) ConnecterChamps();
            }
        }

        void Oublier()
        {
            if (!Confirmer("Oublier cette télé ? Il faudra accepter une nouvelle demande à l'écran.")) return;
            tv.Couper();
            r["cle"] = null;
            r["empreinte"] = null;
            applis = new List<Appli>();
            r.Applis("applis", applis);
            DessinerApplis();
            ChangerEtat("Télé oubliée", false);
        }

        void Activer(TextBox champ)
        {
            string jeton = champ.Text.Trim();
            if (jeton.Length == 0 && r["jeton"].Length == 0)
            {
                Informer("Colle d'abord le jeton.");
                return;
            }
            if (!Regex.IsMatch(jeton, "^[0-9a-zA-Z]*$"))
            {
                Informer("Ce jeton contient des caractères inattendus.");
                return;
            }
            if (jeton.Length > 0) r["jeton"] = jeton;
            champ.Clear();
            if (!ModeDev.Programmer(r, true))
            {
                Informer("Windows a refusé la tâche quotidienne : le jeton sera prolongé à chaque ouverture de l'appli.");
            }
            dev.Text = "Contact de LG…";
            Prolonger();
        }

        void Prolonger()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string echec = null;
                try
                {
                    if (!ModeDev.Renouveler(r)) echec = "Mode développeur : LG refuse le jeton, voir Réglages.";
                }
                catch (Exception)
                {
                    echec = "LG ne répond pas, nouvel essai automatique plus tard.";
                }
                if (IsDisposed) return;
                BeginInvoke(new Action(delegate
                {
                    AfficherDev();
                    if (echec != null) Informer(echec);
                }));
            });
        }

        // ---- Vie de la fenêtre

        void ChangerEtat(string s, bool connecte)
        {
            etat.Text = s;
            etat.ForeColor = connecte ? Ui.CONNECTE : Ui.CLAIR;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ActiveControl = neutre;
            tv.Connecter();
            ModeDev.Verifier(r);
            if (ModeDev.EnRetard(r)) Prolonger();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tv.Couper();
            base.OnFormClosed(e);
        }
    }
}
