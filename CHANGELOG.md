# Historique des versions

### RiftKit 4.1.0 · Windows x64

- Nouveau mode « Sol stable » : DirectX 12 + Nanite, pour garder le terrain visible avec le biais LOD du pilote.
- Alerte quand le mode Performance est combiné au biais LOD NVIDIA (sols invisibles en Battle Royale).
- Le diagnostic affiche le rendu réel : Performance, DirectX 12 ou DirectX 12 + Nanite.
- NVIDIA : « LOD automatique (SGSSAA) » est désactivé avec le biais Potato, sinon le pilote peut remplacer le biais manuel.
- NVIDIA : « Restaurer l’origine » reprend les vraies valeurs d’avant RiftKit, y compris celles sauvegardées par la V2.
- AMD : choix entre « Rendu Performance » et « Sol stable », sans aucun biais LOD forcé.

### RiftKit 4.0.0 · Windows x64

- Nouvelle interface claire et minimale : cartes blanches, accents bleus, police Inter (licence OFL incluse).
- Animations fluides pour le menu, les onglets, les interrupteurs, les curseurs et les changements de page, actives seulement pendant les interactions.
- Interrupteur Mode Performance dans Vidéo et FPS.
- Couleurs prédéfinies et viseurs par défaut sans orange, logo bleu.
- Reprise automatique des préférences et des points de retour de la V3.

### RiftKit 3.0.0 · Windows x64

Téléchargez **RiftKit-v3.0.0-windows-x64.zip** pour obtenir le programme et son guide, ou utilisez directement **RiftKit-V3.exe**. Fermez la V2 avant de lancer la V3. .NET Framework 4.8 est requis.

### Nouveautés
- Comparaison avant/après des couleurs avec un séparateur mobile.
- Saturation NVIDIA et prise en charge expérimentale des sorties AMD ADL2.
- Profil Performance commun, diagnostic local des textures et essai de compatibilité LOD NVIDIA réversible.
- Douze viseurs modifiables, palettes personnelles et mesures réseau à la demande.

### Vérification
Compilation x64 et contrôles intégrés réussis. Le rendu LOD dépend du jeu et du pilote. Le fonctionnement sur une carte AMD physique reste à valider. Le programme n’est pas signé. Les empreintes de téléchargement sont fournies dans **SHA256SUMS.txt**.
