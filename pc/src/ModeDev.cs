using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Windows.Forms;

namespace TelecommandeLG
{
    /// <summary>
    /// Prolonge chaque jour, auprès de LG, la session « Developer Mode » de la télé.
    /// Une tâche planifiée de Windows relance l'appli avec --prolonger, même quand elle est fermée.
    /// </summary>
    static class ModeDev
    {
        public const string ARGUMENT = "--prolonger";
        const string TACHE = "Telecommande LG - mode developpeur";

        static Dictionary<string, object> Appel(string action, string jeton)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            HttpWebRequest h = (HttpWebRequest)WebRequest.Create("https://developer.lge.com/secure/" + action
                + "DevModeSession.dev?sessionToken=" + Uri.EscapeDataString(jeton));
            h.Timeout = 15000;
            h.ReadWriteTimeout = 15000;
            using (WebResponse rep = h.GetResponse())
            using (StreamReader lecteur = new StreamReader(rep.GetResponseStream()))
            {
                return Json.Lire(lecteur.ReadToEnd());
            }
        }

        /// <summary>
        /// À appeler hors du fil de l'interface. Renvoie faux si LG refuse le jeton, lève une
        /// exception si LG ne répond pas. La phrase à afficher est gardée dans « renouvellement ».
        /// </summary>
        public static bool Renouveler(Reglages r)
        {
            string jeton = r["jeton"];
            if (jeton.Length == 0) return true;
            bool ok = Json.Texte(Appel("Reset", jeton), "result") == "success";
            string reste = "";
            if (ok)
            {
                try
                {
                    Dictionary<string, object> rep = Appel("Check", jeton);
                    if (Json.Texte(rep, "result") == "success") reste = Json.Texte(rep, "errorMsg");
                }
                catch (WebException)
                {
                    // la prolongation a réussi, seul le temps restant est inconnu
                }
                r["renouvLe"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            }
            string date = DateTime.Now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
            r["renouvellement"] = !ok ? "Échec le " + date + " : LG refuse ce jeton"
                : "Prolongé le " + date + (reste.Length == 0 ? "" : "\nTemps restant annoncé par LG : " + reste);
            return ok;
        }

        public static bool EnRetard(Reglages r)
        {
            if (r["jeton"].Length == 0) return false;
            DateTime le;
            return !DateTime.TryParse(r["renouvLe"], CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out le) || (DateTime.UtcNow - le).Duration().TotalHours > 20;
        }

        /// <summary>Crée ou supprime la tâche quotidienne. Renvoie faux si Windows la refuse.</summary>
        public static bool Programmer(Reglages r, bool actif)
        {
            string exe = Application.ExecutablePath;
            string arguments = actif
                ? "/Create /F /SC DAILY /ST 12:00 /TN \"" + TACHE + "\" /TR \"\\\"" + exe + "\\\" " + ARGUMENT + "\""
                : "/Delete /F /TN \"" + TACHE + "\"";
            bool ok;
            try
            {
                ProcessStartInfo info = new ProcessStartInfo("schtasks.exe", arguments);
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                using (Process p = Process.Start(info))
                {
                    ok = p.WaitForExit(15000) && p.ExitCode == 0;
                }
            }
            catch (Exception)
            {
                ok = false;
            }
            r["tache"] = actif && ok ? exe : null;
            return ok;
        }

        /// <summary>Si l'appli a changé de dossier, la tâche planifiée doit suivre.</summary>
        public static void Verifier(Reglages r)
        {
            if (r["jeton"].Length > 0 && r["tache"] != Application.ExecutablePath) Programmer(r, true);
        }
    }
}
