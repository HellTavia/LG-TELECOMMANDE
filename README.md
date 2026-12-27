# Télécommande LG

Une télécommande par le réseau local pour les télés LG webOS, en deux versions : **Android** et **PC (Windows)**.
Pas de compte, pas de publicité, aucune bibliothèque externe, moins de 100 Ko chacune.

**La liste des applis vient de la télé elle-même.** Rien n'est écrit dans le code : la même appli
convient donc à n'importe quelle télé LG webOS, sans la modifier.

![Aperçu de la version PC](captures/pc.png)

> **État de la version 1.6 :** essayée seulement avec une télé simulée. Elle n'a pas encore été confirmée
> sur une vraie télé, ni la version PC sur un vrai Windows. Les retours sont les bienvenus.

## Pourquoi

- La télécommande d'origine se perd, et écrire un mot de passe avec ses flèches est pénible.
  Ici, on tape le texte et on l'envoie.
- L'appli officielle demande un compte et fait bien plus que télécommander.
- Les télés passées en **mode développeur** perdent leurs applis si la session n'est pas
  prolongée toutes les 1000 heures. L'appli le fait chaque jour à ta place.

## Ce qu'elle fait

| | Android | PC |
|---|---|---|
| Toutes les touches, couleurs, chiffres, lecture | oui | oui |
| Commande sans regarder | boutons de volume du téléphone | clavier du PC |
| Envoi de texte et de mots de passe | oui | oui |
| Pavé tactile qui déplace le pointeur | au doigt | à la souris |
| Applis et prises HDMI lues sur la télé | oui | oui |
| Épingler ses applis en haut | bouton Épingler | clic droit |
| Allumer la télé | oui | oui |
| Prolonger le mode développeur | tâche Android | tâche planifiée Windows |

Clavier du PC : flèches, Entrée (OK), Retour arrière (Retour), Échap (Quitter), Début (Accueil),
Page haut et bas (chaînes), + et − (son), M (muet), chiffres. Dans un champ de texte, Échap rend le clavier à la télé.

## Ce que tu dois régler pour ta télé

Tout se fait dans l'onglet **Réglages**. Il n'y a rien à changer dans le code.

1. **Adresse de la télé.** Télé allumée et sur le même réseau, appuie sur **Rechercher** et choisis-la.
   Sinon, recopie l'adresse affichée dans les réglages réseau de la télé. Réserve cette adresse dans
   ta box, pour qu'elle ne change pas.
2. **Jumelage.** Accepte la demande affichée sur la télé, la première fois seulement.
   Si rien ne s'affiche, cherche « LG Connect Apps » dans les réglages réseau de la télé et active-le.
3. **Adresse MAC**, facultative, seulement pour allumer la télé. Elle est dans les réglages réseau de
   la télé : prends celle du Wi-Fi ou celle du câble, selon ton branchement. Active aussi l'allumage par le réseau sur
   la télé (« Mobile TV On » ou « Allumer via Wi-Fi », selon le modèle).
4. **Jeton de session**, facultatif, seulement pour le mode développeur : recopie celui de l'appli
   Developer Mode de la télé, puis appuie sur Activer.

## Ce que tu peux changer dans le code

| Pour changer… | Android (`android/src/fr/telecommande/lg/`) | PC (`pc/src/`) |
|---|---|---|
| les boutons et leur place | `MainActivity.java`, `pageTelecommande()` | `Fenetre.cs`, `PageTouches()` |
| les couleurs | début de `MainActivity.java` | début de `Briques.cs` |
| les touches du clavier | | `Fenetre.cs`, `CLAVIER` |
| la vitesse du pointeur | `PaveTactile`, les `* 3` | `BrancherPave()`, les `* 3` |
| ce qu'on demande à la télé | `Tele.java` | `Tele.cs` |
| le nom technique de l'appli | `package` dans `AndroidManifest.xml` et les fichiers Java | |

Un bouton est une ligne du genre `touche("Muet", "MUTE", null)` : le texte affiché, puis le nom de la
touche pour la télé. Si tu publies ta propre version Android, change le nom technique et signe avec ta clé.

## Quelles télés

| Télé | Connexion | État |
|---|---|---|
| Avant 2018 (webOS 1 à 3) | port 3000, non chiffré, essayé si le 3001 ne répond pas | essayé avec une télé simulée |
| **webOS 4 (2018 et 2019)** | port 3001, chiffré | devrait marcher, **pas encore essayé sur une vraie télé** |
| Plus récentes | port 3001, chiffré | devrait marcher, pas encore essayé avec la version 1.6 |

Pour webOS 4, les bibliothèques reconnues (Connect SDK de LG, bscpylgtv, aiowebostv) emploient les mêmes ports et les
mêmes commandes, y compris pour la liste des applis. Des télés mises à jour en webOS 26 refusent les applis qui
présentent une ancienne signature de LG ; celle-ci n'en utilise pas.

Un essai sur ta télé ? Ouvre une [issue](https://github.com/HellTavia/LG-TELECOMMANDE/issues) avec le modèle et la version de webOS.

## Comment ça marche

1. **Connexion.** L'appli ouvre un WebSocket vers la télé (`WsClient`) et demande à être acceptée.
   La clé reçue est gardée sur l'appareil.
2. **Sécurité.** Le certificat de la télé est auto-signé, donc invérifiable. L'appli retient celui du premier
   jumelage et refuse ensuite tout autre certificat. Une télé jumelée en chiffré n'est plus jamais
   contactée sans chiffrement. LG semble mettre le même certificat dans beaucoup de télés :
   il protège d'un autre appareil, pas d'une autre télé LG.
3. **Commandes.** `Tele` utilise deux connexions : l'une pour les demandes `ssap://` (ouvrir une appli,
   écrire du texte), l'autre pour les touches et le pointeur.
4. **Liste des applis.** L'appli demande `listLaunchPoints` et s'y abonne : une appli installée sur la télé apparaît
   aussitôt. `getExternalInputList` ajoute les prises HDMI. La dernière liste est gardée pour le démarrage suivant.
5. **Allumage.** Une télé éteinte n'écoute plus : l'appli envoie un signal Wake-on-LAN à son adresse MAC.
6. **Mode développeur.** `RenewJob` (Android) ou `ModeDev` (PC) appelle chaque jour le site de LG avec ton
   jeton, et te prévient s'il est refusé. Il n'est envoyé qu'à `developer.lge.com`. Tout le reste passe
   par ton réseau local.

## Installer

Les fichiers prêts à l'emploi sont dans les [Releases](https://github.com/HellTavia/LG-TELECOMMANDE/releases).

- **Android 8 ou plus** : installe `TelecommandeLG-1.6.apk`.
- **Windows 10 ou 11** : lance `TelecommandeLG.exe`, rien à installer. L'exécutable n'est pas signé, Windows peut
  donc afficher un avertissement au premier lancement.

Sur PC, les réglages sont dans `%APPDATA%\TelecommandeLG\reglages.json`. Ce fichier contient ta clé de
jumelage et ton jeton : ne le partage pas. Avant de supprimer l'appli, appuie sur **Désactiver** pour enlever
la tâche planifiée.

## Compiler

**PC** : double-clique sur `pc\build.bat`. Il utilise le compilateur C# déjà présent dans Windows.

**Android** : JDK 17 ou plus, `zip` et le SDK Android (build-tools 35 ou plus, une plateforme 34 ou plus). Pas de Gradle.

    KS_PASS='ton mot de passe' ANDROID_HOME=/chemin/sdk ./android/build.sh

Le script crée une clé de signature si tu n'en as pas. Garde-la hors du dépôt : toutes les mises à
jour doivent être signées avec la même.

## Limites

- Une seule télé à la fois.
- Le texte ne part que si un champ est sélectionné sur la télé.
- La recherche suppose un réseau domestique classique (255 adresses). Une adresse trouvée sur le seul
  port 3000 peut être un autre appareil qu'une télé.
- Si les prises HDMI manquent dans la liste, fais **Oublier cette télé** puis jumelle-la de nouveau.

## Licence

Copyright (C) 2026 fLO

Télécommande LG est un logiciel libre : tu peux la redistribuer et la modifier selon les termes de la
**GNU General Public License**, version 3 ou, à ton choix, toute version ultérieure. Elle est fournie
**sans aucune garantie**. Le texte complet est dans [LICENSE](LICENSE).

En résumé : chacun peut utiliser, étudier, modifier et partager ce projet, à condition que toute version
redistribuée reste sous la même licence, avec son code source.

Projet personnel, sans lien avec LG Electronics.
