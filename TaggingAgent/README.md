# Tagging local de Galerie

Galerie conserve les tâches et les tags dans PostgreSQL. L’agent Windows récupère les aperçus par HTTPS et exécute Qwen3-VL 4B Instruct sur le GPU avec PyTorch/CUDA. Il propose jusqu’à trois tags français par photo. Les galeries sont activées individuellement. Les vidéos, la corbeille et les dossiers privés avec leurs sous-dossiers sont exclus.

## Activer une galerie pilote

Déployer le serveur avec les migrations de tagging, appliquées au démarrage comme les autres migrations. Définir les variables ci-dessous dans la configuration du serveur. Utiliser l’identifiant numérique de la galerie et créer un jeton aléatoire d’au moins 32 caractères. Conserver le jeton dans la configuration privée du serveur et du PC.

| Variable serveur | Valeur |
|---|---|
| `PhotoTagging__AgentToken` | Jeton de l’agent |
| `PhotoTagging__PipelineVersion` | `qwen3-vl-fr-v1` par défaut |

Un administrateur global active **Tagging automatique** dans les paramètres de la galerie, puis enregistre. Ce réglage est enregistré en base et s’applique sans redémarrage. Les anciennes variables `PhotoTagging__GalleryIds__*` restent utilisées pour les galeries dont le réglage n’a jamais été enregistré.

Sur le PC, utiliser Python 3.13 et un pilote NVIDIA compatible CUDA 13.0. Avec le gestionnaire Python pour Windows, `py install 3.13` installe cette version si elle manque. Lancer ensuite ces commandes PowerShell depuis la racine du dépôt.

```powershell
py -3.13 -m venv "$env:LOCALAPPDATA\Galerie\tagging-venv"
$taggingPython = "$env:LOCALAPPDATA\Galerie\tagging-venv\Scripts\python.exe"
& $taggingPython -m pip install torch==2.10.0 torchvision==0.25.0 --index-url https://download.pytorch.org/whl/cu130
& $taggingPython -m pip install -r TaggingAgent\requirements.txt
& $taggingPython TaggingAgent\agent.py --image 'C:\Photos\exemple.jpg'
```

Le premier lancement télécharge les poids du modèle. Après leur mise en cache, `HF_HUB_OFFLINE=1` permet d’utiliser cette copie locale. Les aperçus traités par l’agent restent en mémoire. [Versions de PyTorch](https://pytorch.org/get-started/previous-versions/) · [Qwen3-VL 4B Instruct](https://huggingface.co/Qwen/Qwen3-VL-4B-Instruct)

Définir `GALERIE_TAGGING_TOKEN` dans l’environnement de l’agent avec le même jeton que sur le serveur. Puis démarrer l’agent.

```powershell
$env:GALERIE_TAGGING_URL = 'https://galerie.example.net'
$env:GALERIE_TAGGING_PIPELINE = 'qwen3-vl-fr-v1'
& $taggingPython TaggingAgent\agent.py
```

Pour le lancer à chaque ouverture de session Windows, créer une tâche planifiée sous le compte qui a téléchargé le modèle. Utiliser le chemin absolu de `python.exe` et de `agent.py`, et configurer les variables pour le compte qui exécute la tâche.

La page **Paramètres → Services en background** affiche la connexion de l’agent et l’heure de son dernier signal. L’agent envoie un signal toutes les 15 secondes, même en pause GPU. Au-delà de 45 secondes sans signal, il apparaît hors ligne.

## Charge GPU

L’agent réserve une photo à la fois. Il utilise `nvidia-smi` pour mesurer la charge de la carte CUDA avant de réserver une tâche et avant l’inférence. Après son propre calcul, il laisse passer la fenêtre de mesure du pilote. Le seuil est de 15 % par défaut. L’option `--max-gpu-load 10` permet par exemple de le ramener à 10 %.

Si la charge dépasse le seuil ou si la mesure est indisponible, l’agent décharge Qwen et vérifie à nouveau la carte toutes les cinq secondes. Il reprend après deux mesures consécutives sous le seuil. Une photo déjà réservée retourne dans la file sans consommer de tentative. Si une autre application démarre pendant une inférence, cette inférence se termine avant la mise en pause. L’agent libère aussi la mémoire du modèle quand la file est vide.

## Rattraper les photos existantes

Dans les paramètres d’une galerie, activer **Tagging automatique** et **Rattrapage automatique**, puis enregistrer. Galerie met les anciennes photos en file par petits lots à la demande de l’agent. Les nouvelles photos restent prioritaires. Désactiver le rattrapage met en pause les tâches automatiques encore en attente.

Les appels suivants utilisent la session d’un administrateur de Galerie. Le jeton de l’agent donne accès aux routes de traitement.

| Appel | Résultat |
|---|---|
| `POST /api/tagging/admin/{galleryId}/backfill?count=100` | Ajoute jusqu’à 100 photos existantes et renvoie `added`. Répéter jusqu’à `added: 0`. |
| `GET /api/tagging/admin/{galleryId}/status` | Renvoie les compteurs `pending`, `leased`, `completed` et `failed`. |
| `POST /api/tagging/admin/{galleryId}/retry-failed` | Remet les tâches échouées en file. |

Les nouvelles photos détectées par le scan passent en priorité. Quand l’agent s’arrête en cours de traitement, ses réservations expirent au bout de dix minutes. Après cinq tentatives infructueuses, la tâche apparaît dans `failed`.

Les tags sont cherchables dans la recherche existante. Utiliser `--image` pour examiner les tags proposés sur une miniature avant le rattrapage. Qwen produit directement les tags, qui sont enregistrés sans score.

Changer la version du pipeline sur le serveur et l’agent après une modification du modèle ou de la consigne Qwen, puis relancer le rattrapage. La recherche utilise les tags de la version configurée au fur et à mesure qu’ils sont recalculés.

Galerie crée une nouvelle révision lors d’une rotation effectuée dans l’application. Le scan actuel identifie les fichiers par leur nom dans le dossier. Un remplacement direct dans le stockage sous le même nom peut laisser l’ancienne miniature et les anciens tags en place.
