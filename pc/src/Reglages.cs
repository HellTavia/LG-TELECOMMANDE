using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace TelecommandeLG
{
    /// <summary>Lecture et écriture de JSON, sans jamais échouer sur un champ absent.</summary>
    static class Json
    {
        static JavaScriptSerializer Outil()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            return s;
        }

        /// <summary>Objet JSON écrit sous la forme clé, valeur, clé, valeur…</summary>
        public static Dictionary<string, object> Objet(params object[] paires)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            for (int i = 0; i < paires.Length; i += 2) d[(string)paires[i]] = paires[i + 1];
            return d;
        }

        public static string Ecrire(object o)
        {
            return Outil().Serialize(o);
        }

        public static Dictionary<string, object> Lire(string texte)
        {
            try
            {
                return Outil().DeserializeObject(texte) as Dictionary<string, object>
                    ?? new Dictionary<string, object>();
            }
            catch (Exception)
            {
                return new Dictionary<string, object>();
            }
        }

        public static string Texte(Dictionary<string, object> d, string cle)
        {
            object v;
            return d.TryGetValue(cle, out v) && v != null ? v.ToString() : "";
        }

        public static Dictionary<string, object> Sous(Dictionary<string, object> d, string cle)
        {
            object v;
            return (d.TryGetValue(cle, out v) ? v as Dictionary<string, object> : null)
                ?? new Dictionary<string, object>();
        }

        /// <summary>Les objets d'une liste, ou null si la liste est absente.</summary>
        public static List<Dictionary<string, object>> Liste(Dictionary<string, object> d, string cle)
        {
            object v;
            IEnumerable suite = d.TryGetValue(cle, out v) && !(v is string) ? v as IEnumerable : null;
            if (suite == null) return null;
            List<Dictionary<string, object>> r = new List<Dictionary<string, object>>();
            foreach (object o in suite)
            {
                Dictionary<string, object> element = o as Dictionary<string, object>;
                if (element != null) r.Add(element);
            }
            return r;
        }
    }

    /// <summary>
    /// Tout ce que l'appli retient, dans %APPDATA%\TelecommandeLG\reglages.json.
    /// Ce fichier contient la clé de jumelage et le jeton : il ne se partage pas.
    /// </summary>
    class Reglages
    {
        readonly string fichier;
        readonly object verrou = new object();
        readonly Dictionary<string, object> valeurs;

        public Reglages()
        {
            string dossier = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TelecommandeLG");
            Directory.CreateDirectory(dossier);
            fichier = Path.Combine(dossier, "reglages.json");
            valeurs = File.Exists(fichier) ? Json.Lire(File.ReadAllText(fichier)) : new Dictionary<string, object>();
        }

        public string this[string cle]
        {
            get
            {
                lock (verrou) return Json.Texte(valeurs, cle);
            }
            set
            {
                Changer(cle, string.IsNullOrEmpty(value) ? null : value);
            }
        }

        public List<Appli> Applis(string cle)
        {
            List<Appli> r = new List<Appli>();
            lock (verrou)
            {
                foreach (Dictionary<string, object> o in Json.Liste(valeurs, cle)
                    ?? new List<Dictionary<string, object>>())
                {
                    r.Add(new Appli(Json.Texte(o, "nom"), Json.Texte(o, "id")));
                }
            }
            return r;
        }

        public void Applis(string cle, List<Appli> liste)
        {
            List<object> a = new List<object>();
            foreach (Appli x in liste) a.Add(Json.Objet("nom", x.Nom, "id", x.Id));
            Changer(cle, a.ToArray());
        }

        void Changer(string cle, object valeur)
        {
            lock (verrou)
            {
                if (valeur == null) valeurs.Remove(cle);
                else valeurs[cle] = valeur;
                // Écrit à côté puis remplace : une coupure ne laisse pas un fichier à moitié écrit.
                string essai = fichier + ".tmp";
                File.WriteAllText(essai, Json.Ecrire(valeurs));
                if (File.Exists(fichier)) File.Replace(essai, fichier, null);
                else File.Move(essai, fichier);
            }
        }
    }

    /// <summary>Une appli ou une prise de la télé : son nom affiché et son identifiant webOS.</summary>
    class Appli
    {
        public readonly string Nom;
        public readonly string Id;

        public Appli(string nom, string id)
        {
            Nom = nom.Length > 0 ? nom : id;
            Id = id;
        }
    }
}
