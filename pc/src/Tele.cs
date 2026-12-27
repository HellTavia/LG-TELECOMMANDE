using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace TelecommandeLG
{
    /// <summary>
    /// Dialogue avec une télé LG webOS. Deux connexions : la principale (commandes ssap://) et
    /// celle du pointeur (touches et souris), dont la télé donne l'adresse.
    /// </summary>
    class Tele
    {
        const string LISTE_APPLIS = "ssap://com.webos.applicationManager/listLaunchPoints";

        static readonly int[] Delais = { 2, 5, 10 };

        /// <summary>Autorisations demandées à la télé. En changer oblige à refaire le jumelage.</summary>
        static readonly string[] Autorisations =
        {
            "LAUNCH", "CONTROL_INPUT_TEXT", "CONTROL_MOUSE_AND_KEYBOARD",
            "READ_INSTALLED_APPS", "READ_RUNNING_APPS", "READ_INPUT_DEVICE_LIST"
        };

        readonly Reglages r;
        readonly SynchronizationContext ui;
        readonly BlockingCollection<Action> envois = new BlockingCollection<Action>();
        readonly ConcurrentDictionary<string, Action<Dictionary<string, object>>> attente =
            new ConcurrentDictionary<string, Action<Dictionary<string, object>>>();
        readonly object verrou = new object();
        volatile WsClient ws;
        volatile WsClient ptr;
        volatile bool encours;
        /// <summary>Change à chaque (dé)connexion : ce qui vient d'une ancienne session est ignoré.</summary>
        volatile int session;
        int numero;
        int essais;
        List<Appli> applis = new List<Appli>();
        List<Appli> prises = new List<Appli>();

        /// <summary>Phrase à afficher, et vrai si la télé est prête.</summary>
        public event Action<string, bool> Etat;

        /// <summary>Applis et prises annoncées par la télé, à chaque changement.</summary>
        public event Action<List<Appli>> Applis;

        /// <summary>À créer depuis le fil de l'interface : les événements y sont renvoyés.</summary>
        public Tele(Reglages reglages)
        {
            r = reglages;
            ui = SynchronizationContext.Current;
            Thread fil = new Thread(delegate()
            {
                foreach (Action a in envois.GetConsumingEnumerable()) a();
            });
            fil.IsBackground = true;
            fil.Name = "tele-envoi";
            fil.Start();
        }

        public bool Pret
        {
            get { return ws != null && ptr != null; }
        }

        void Poster(int s, Action a)
        {
            ui.Post(delegate { if (s == session) a(); }, null);
        }

        void Dire(int s, string texte, bool connecte)
        {
            Poster(s, delegate { Etat(texte, connecte); });
        }

        void PlusTard(int s, int ms, Action a)
        {
            Task.Delay(ms).ContinueWith(delegate { Poster(s, a); });
        }

        static void Fil(Action a)
        {
            Thread t = new Thread(delegate() { a(); });
            t.IsBackground = true;
            t.Start();
        }

        // ---- Connexion

        public void Connecter()
        {
            Connecter(0);
        }

        void Connecter(int dejaFaits)
        {
            lock (verrou)
            {
                if (encours) return;
                Couper(true);
                essais = dejaFaits;
                int s = session;
                if (r["ip"].Length == 0)
                {
                    Dire(s, "Indique l'adresse de la télé dans Réglages", false);
                    return;
                }
                encours = true;
                Dire(s, "Connexion à la télé…", false);
                Fil(delegate { Ouvrir(s); });
            }
        }

        /// <summary>
        /// Port 3001 chiffré d'abord : c'est celui des télés récentes. Les plus anciennes n'ont que
        /// le port 3000, non chiffré. On n'y revient jamais pour une télé déjà jumelée en chiffré.
        /// </summary>
        WsClient Joindre()
        {
            string empreinte = r["empreinte"].Length > 0 ? r["empreinte"] : null;
            try
            {
                return new WsClient("wss://" + r["ip"] + ":3001", empreinte);
            }
            catch (Exception)
            {
                if (empreinte != null) throw;
            }
            return new WsClient("ws://" + r["ip"] + ":3000", null);
        }

        void Ouvrir(int s)
        {
            WsClient c = null;
            try
            {
                c = Joindre();
                if (s != session)
                {
                    c.Fermer();
                    return;
                }
                ws = c;
                WsClient client = c;
                c.Ecouter(delegate(string texte) { Recu(s, client, Json.Lire(texte)); },
                    delegate(string raison) { Perdu(s, raison); });
                Dictionary<string, object> demande = Json.Objet(
                    "forcePairing", false,
                    "pairingType", "PROMPT",
                    "manifest", Json.Objet("manifestVersion", 1, "appVersion", "1.0", "permissions", Autorisations));
                if (r["cle"].Length > 0) demande["client-key"] = r["cle"];
                else Dire(s, "Accepte la demande sur la télé (Oui)", false);
                c.Envoyer(Json.Ecrire(Json.Objet("type", "register", "id", "reg", "payload", demande)));
            }
            catch (AutreTeleException)
            {
                Perdu(s, "Ce n'est pas la télé enregistrée (voir Réglages, Oublier cette télé)");
            }
            catch (Exception)
            {
                if (c != null) c.Fermer();
                Perdu(s, "Télé introuvable : éteinte ou autre réseau ?");
            }
            finally
            {
                if (s == session) encours = false;
            }
        }

        /// <summary>Connexion perdue : on réessaie seulement si elle avait déjà marché.</summary>
        void Perdu(int s, string raison)
        {
            lock (verrou)
            {
                if (s != session) return;
                bool reessayer = ptr != null || essais > 0;
                Couper(false);
                if (!reessayer || essais >= Delais.Length)
                {
                    essais = 0;
                    Dire(s, raison, false);
                    return;
                }
                int delai = Delais[essais++];
                int faits = essais;
                Dire(s, raison + ", nouvel essai dans " + delai + " s", false);
                PlusTard(s, delai * 1000, delegate { Connecter(faits); });
            }
        }

        void Recu(int s, WsClient client, Dictionary<string, object> m)
        {
            if (s != session) return;
            string id = Json.Texte(m, "id");
            string type = Json.Texte(m, "type");
            Dictionary<string, object> contenu = Json.Sous(m, "payload");
            if (id == "reg")
            {
                if (type == "error")
                {
                    string erreur = Json.Texte(m, "error");
                    if (erreur.Contains("403") || erreur.Contains("401")) r["cle"] = null;
                    Perdu(s, "Demande refusée ou expirée");
                }
                else if (type == "registered")
                {
                    r["cle"] = Json.Texte(contenu, "client-key");
                    r["empreinte"] = client.Empreinte;
                    Demande("ssap://com.webos.service.networkinput/getPointerInputSocket", null,
                        delegate(Dictionary<string, object> rep)
                        {
                            Fil(delegate { OuvrirPointeur(s, Json.Texte(rep, "socketPath")); });
                        });
                }
                return;
            }
            Action<Dictionary<string, object>> suite;
            // Un abonnement (s…) reçoit plusieurs réponses, une demande une seule.
            if (id.StartsWith("s") ? !attente.TryGetValue(id, out suite) : !attente.TryRemove(id, out suite)) return;
            if (type != "error")
            {
                Poster(s, delegate { suite(contenu); });
            }
            else if (id.StartsWith("r"))
            {
                Dire(s, "La télé a refusé l'action", false);
                PlusTard(s, 3000, delegate { if (Pret) Etat("Connecté", true); });
            }
        }

        void OuvrirPointeur(int s, string adresse)
        {
            try
            {
                WsClient c = new WsClient(adresse, r["empreinte"].Length > 0 ? r["empreinte"] : null);
                lock (verrou)
                {
                    if (s != session || ws == null)
                    {
                        c.Fermer();
                        return;
                    }
                    ptr = c;
                    essais = 0;
                }
                c.Ecouter(delegate { }, delegate(string raison) { Perdu(s, raison); });
                Dire(s, "Connecté", true);
                LireApplis();
                Poster('s', LISTE_APPLIS, null, AppliRecues);
                Poster('d', "ssap://tv/getExternalInputList", null, PrisesRecues);
            }
            catch (Exception)
            {
                Perdu(s, "Commandes indisponibles");
            }
        }

        public void Couper()
        {
            lock (verrou)
            {
                essais = 0;
                Couper(true);
            }
        }

        void Couper(bool nouvelleSession)
        {
            if (nouvelleSession)
            {
                session++;
                encours = false;
            }
            WsClient a = ws;
            WsClient b = ptr;
            ws = null;
            ptr = null;
            attente.Clear();
            if (a != null) a.Fermer();
            if (b != null) b.Fermer();
        }

        // ---- Liste des applis : c'est la télé qui la donne

        void LireApplis()
        {
            Poster('d', LISTE_APPLIS, null, AppliRecues);
        }

        void AppliRecues(Dictionary<string, object> rep)
        {
            List<Dictionary<string, object>> points = Json.Liste(rep, "launchPoints");
            if (points == null)
            {
                // Une appli vient d'être installée ou retirée : la télé n'annonce que celle-là.
                LireApplis();
                return;
            }
            List<Appli> liste = new List<Appli>();
            foreach (Dictionary<string, object> o in points)
            {
                liste.Add(new Appli(Json.Texte(o, "title"), Json.Texte(o, "id")));
            }
            applis = liste;
            Annoncer();
        }

        void PrisesRecues(Dictionary<string, object> rep)
        {
            List<Appli> liste = new List<Appli>();
            foreach (Dictionary<string, object> o in Json.Liste(rep, "devices")
                ?? new List<Dictionary<string, object>>())
            {
                liste.Add(new Appli(Json.Texte(o, "label"), Json.Texte(o, "appId")));
            }
            prises = liste;
            Annoncer();
        }

        void Annoncer()
        {
            if (applis.Count == 0) return;
            List<Appli> tout = new List<Appli>();
            HashSet<string> vus = new HashSet<string>();
            foreach (List<Appli> l in new[] { applis, prises })
            {
                foreach (Appli a in l)
                {
                    if (a.Id.Length > 0 && vus.Add(a.Id)) tout.Add(a);
                }
            }
            Applis(tout);
        }

        // ---- Commandes

        public void Demande(string uri, object contenu, Action<Dictionary<string, object>> suite)
        {
            Poster('r', uri, contenu, suite);
        }

        /// <param name="genre">r : demande ; d : demande dont un refus reste discret ; s : abonnement</param>
        void Poster(char genre, string uri, object contenu, Action<Dictionary<string, object>> suite)
        {
            WsClient c = ws;
            int s = session;
            if (c == null)
            {
                Dire(s, "Télé non connectée", false);
                return;
            }
            string id = genre.ToString() + Interlocked.Increment(ref numero);
            attente[id] = suite ?? delegate { };
            string texte = Json.Ecrire(Json.Objet("type", genre == 's' ? "subscribe" : "request", "id", id,
                "uri", uri, "payload", contenu ?? Json.Objet()));
            Envoi(s, c, texte);
        }

        void Envoi(int s, WsClient c, string texte)
        {
            envois.Add(delegate
            {
                try
                {
                    c.Envoyer(texte);
                }
                catch (Exception)
                {
                    Perdu(s, "Connexion perdue");
                }
            });
        }

        void Pointeur(string texte)
        {
            WsClient c = ptr;
            int s = session;
            if (c == null) Dire(s, "Télé non connectée", false);
            else Envoi(s, c, texte);
        }

        public void Touche(string nom)
        {
            Pointeur("type:button\nname:" + nom + "\n\n");
        }

        public void Clic()
        {
            Pointeur("type:click\n\n");
        }

        public void Bouger(int dx, int dy)
        {
            Pointeur("type:move\ndx:" + dx + "\ndy:" + dy + "\ndown:0\n\n");
        }

        public void Defiler(int dy)
        {
            Pointeur("type:scroll\ndx:0\ndy:" + dy + "\n\n");
        }

        public void Texte(string texte, Action<Dictionary<string, object>> suite)
        {
            Demande("ssap://com.webos.service.ime/insertText", Json.Objet("text", texte, "replace", 0), suite);
        }

        public void Effacer(int combien)
        {
            Demande("ssap://com.webos.service.ime/deleteCharacters", Json.Objet("count", combien), null);
        }

        public void Entree()
        {
            Demande("ssap://com.webos.service.ime/sendEnterKey", null, null);
        }

        public void Lancer(string appli)
        {
            Demande("ssap://system.launcher/launch", Json.Objet("id", appli), null);
        }

        // ---- Réseau

        /// <summary>Réveille la télé (Wake-on-LAN) : son adresse MAC, répétée 16 fois, à tout le réseau.</summary>
        public void Allumer()
        {
            string mac = r["mac"];
            string ip = r["ip"];
            if (mac.Length != 12 || ip.Length == 0) return;
            byte[] b = new byte[102];
            for (int i = 0; i < 6; i++) b[i] = 0xFF;
            for (int i = 6; i < b.Length; i++) b[i] = Convert.ToByte(mac.Substring(i % 6 * 2, 2), 16);
            try
            {
                using (UdpClient u = new UdpClient())
                {
                    u.EnableBroadcast = true;
                    IPEndPoint tous = new IPEndPoint(
                        IPAddress.Parse(ip.Substring(0, ip.LastIndexOf('.')) + ".255"), 9);
                    for (int i = 0; i < 3; i++) u.Send(b, b.Length, tous);
                }
            }
            catch (SocketException)
            {
                // pas de réseau : la connexion qui suit le dira
            }
        }

        /// <summary>Cherche sur le réseau les appareils qui écoutent sur les ports des télés webOS.</summary>
        public void Chercher(Action<List<string>> fini)
        {
            Fil(delegate
            {
                List<string> trouvees = new List<string>();
                foreach (string reseau in Reseaux())
                {
                    foreach (string ip in Balayer(reseau, 3001)) if (!trouvees.Contains(ip)) trouvees.Add(ip);
                    foreach (string ip in Balayer(reseau, 3000)) if (!trouvees.Contains(ip)) trouvees.Add(ip);
                }
                ui.Post(delegate { fini(trouvees); }, null);
            });
        }

        /// <summary>Débuts d'adresse (« 192.168.1. ») des cartes reliées à une box.</summary>
        static HashSet<string> Reseaux()
        {
            HashSet<string> r = new HashSet<string>();
            foreach (NetworkInterface carte in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (carte.OperationalStatus == OperationalStatus.Down
                    || carte.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                IPInterfaceProperties p = carte.GetIPProperties();
                if (p.GatewayAddresses.Count == 0) continue;
                foreach (UnicastIPAddressInformation a in p.UnicastAddresses)
                {
                    if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    string ip = a.Address.ToString();
                    r.Add(ip.Substring(0, ip.LastIndexOf('.') + 1));
                }
            }
            return r;
        }

        static List<string> Balayer(string reseau, int port)
        {
            List<string> r = new List<string>();
            TcpClient[] essais = new TcpClient[255];
            for (int i = 1; i < 255; i++)
            {
                essais[i] = new TcpClient();
                // L'échec est normal (personne à cette adresse) : on note juste qu'il a été vu.
                essais[i].ConnectAsync(reseau + i, port).ContinueWith(delegate(Task t) { t.Exception.ToString(); },
                    TaskContinuationOptions.OnlyOnFaulted);
            }
            Thread.Sleep(2000);
            for (int i = 1; i < 255; i++)
            {
                if (essais[i].Client != null && essais[i].Connected) r.Add(reseau + i);
                essais[i].Close();
            }
            return r;
        }
    }
}
