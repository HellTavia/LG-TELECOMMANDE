using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Télécommande LG")]
[assembly: AssemblyProduct("Télécommande LG")]
[assembly: AssemblyCopyright("Copyright (C) 2026 fLO, GPL-3.0-or-later")]
[assembly: AssemblyVersion("1.6.0.0")]

namespace TelecommandeLG
{
    static class Programme
    {
        [STAThread]
        static void Main(string[] arguments)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Reglages reglages = new Reglages();
            if (arguments.Length > 0 && arguments[0] == ModeDev.ARGUMENT)
            {
                ProlongerSansFenetre(reglages);
                return;
            }
            Application.Run(new Fenetre(reglages));
        }

        /// <summary>Lancé chaque jour par la tâche planifiée : ne se montre que si LG refuse le jeton.</summary>
        static void ProlongerSansFenetre(Reglages reglages)
        {
            try
            {
                if (ModeDev.Renouveler(reglages)) return;
            }
            catch (Exception)
            {
                return; // LG ou le réseau ne répond pas : nouvel essai demain
            }
            MessageBox.Show("Le renouvellement automatique du mode développeur a échoué.\n"
                + "Ouvre Developer Mode sur la télé et recopie le nouveau jeton dans Réglages.", "Télécommande LG",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
