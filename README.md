# RiftKit · Fortnite sur Windows

Application portable en français pour personnaliser le viseur, ajuster les couleurs et vérifier les réglages graphiques utilisés par Fortnite. La V4 adopte une interface claire et minimale, avec des animations fluides.

**[Télécharger RiftKit 4.1.0 pour Windows x64](https://github.com/kokomangokursun-design/RiftKit/releases/latest/download/RiftKit-v4.1.0-windows-x64.zip)** · [Toutes les versions](https://github.com/kokomangokursun-design/RiftKit/releases) · [Guide détaillé](docs/Guide.txt)

![Studio de viseurs et comparaison avant/après des couleurs](docs/Apercu-V4.png)

## Démarrage rapide

1. Télécharge l’archive Windows dans **Releases**, puis extrais-la dans un dossier où ton compte peut écrire.
2. Ferme les anciennes versions. Lance l’application. Windows 10 ou 11 x64 et .NET Framework 4.8 sont requis.
3. Dans **Viseurs** et **Couleurs**, active uniquement les fonctions que tu souhaites utiliser. Pour les superpositions, préfère le mode fenêtré plein écran.
4. Avant de changer les textures ou le profil NVIDIA, ferme Fortnite et vérifie les différences proposées.

## Fonctions

| Outil | Utilisation |
| --- | --- |
| Studio de viseurs | 12 modèles, taille, écart, contour, point central, couleurs et aperçu à taille réelle. |
| Couleurs | Six ambiances, palette personnelle et comparaison avant/après simulée. La saturation dépend du pilote de l’écran. |
| Potato Graphics | Réglages de textures et mode Performance, sans modifier la résolution 3D. |
| Diagnostic | Lecture locale des indicateurs du dernier lancement : API, profil, textures et filtrage. |
| Réseau | Mesures ICMP à la demande et mode Wi-Fi multimédia facultatif. |

**Raccourcis** : `Ctrl + Alt + F8` pour le viseur, `Ctrl + Alt + F9` pour les couleurs. Après autorisation, ils ne sont actifs que quand Fortnite est au premier plan.

## Compatibilité et retour arrière

- **NVIDIA** : vibrance numérique et profil de filtrage Fortnite via NVAPI. Le mode LOD expérimental peut être ignoré par DirectX 12, dégrader l’image ou réduire les FPS. **Restaurer l’origine** revient aux réglages initiaux du pilote.
- **AMD** : saturation via ADL2 si l’écran et le pilote la prennent en charge. L’intégration AMD n’a pas été testée sur une carte Radeon physique. Le réglage LOD NVIDIA n’est pas proposé sur Radeon.
- **Les deux** : la saturation s’applique à l’écran entier pendant que Fortnite a le focus. La valeur précédente est rétablie à la sortie normale. Conserve le dossier `Donnees-V4` pour garder tes réglages et sauvegardes. L’onglet **Sauvegardes** concerne les options vidéo du jeu.

Aucun gain de performances ou de latence n’est garanti. Application indépendante, non affiliée à Epic Games, AMD ou NVIDIA. Vérifie les règles de ton mode de jeu et de tes tournois.

## Compiler et vérifier

Avec le SDK .NET 8 ou supérieur installé, depuis la racine du dépôt dans **Windows PowerShell 5.1** :

```powershell
.\Compiler.ps1
```

La commande compile les sources C# dans `src`, lance les contrôles intégrés, puis crée dans `dist` l’application, l’archive portable et les empreintes SHA-256. Le binaire n’est pas signé numériquement. Pour vérifier un téléchargement, compare l’empreinte obtenue avec celle publiée dans la même release :

```powershell
Get-FileHash .\RiftKit-v4.1.0-windows-x64.zip -Algorithm SHA256
```

[Historique des changements](CHANGELOG.md) · [Guide et références techniques](docs/Guide.txt)
