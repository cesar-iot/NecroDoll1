# Doll Character Creator — guide de reprise

## Direction retenue

- Doll est le personnage unique utilisé par le Creator et le gameplay.
- L'interface et la disposition de la scène sont conservées.
- La bibliothèque, les prefabs, matériaux, textures et miniatures restent assignés manuellement dans l'Inspector. Aucun asset n'est généré ou détecté automatiquement.
- Les couleurs des vêtements/accessoires combinent une palette globale et des overrides par asset. Les cheveux utilisent leur shader dédié.

## Première ouverture dans Unity

1. Importer/mettre à jour le dossier `Assets` dans le projet Unity d'origine.
2. Ouvrir `DollCreatorStandalone/Scenes/DollCreator_Standalone.unity`.
3. Sélectionner l'objet portant `DollCreatorManager`.
4. Dans **Outils du personnage**, cliquer une seule fois sur **Migrer les sliders actuels vers le rig Doll (conserver les valeurs)**.
5. Enregistrer la scène (`Ctrl+S`).
6. Cliquer sur **Contrôler toute la configuration Doll Creator** et consulter le rapport dans la Console.

La migration conserve les valeurs des sliders, puis remplace leurs anciennes cibles par les bones du rig convenu : `root`, `pelvis`, `spine_01`, `spine_02`, `neck`, `head`, les articulations des bras et jambes suffixées `_l` / `_r`, et les bones faciaux listés plus bas. Les contrôles de longueur déduisent l'axe depuis le bone enfant. Les bones du nouveau rig doivent être importés avant que leurs sliders soient disponibles.

Ne pas cliquer sur **Recréer le profil morphologique adapté à Doll.fbx** sauf si tu acceptes de remplacer les paramètres et leurs valeurs actuels.

## Caméra

- Glisser dans la zone de prévisualisation : orbite.
- Molette : zoom ancré sur la position du pointeur. Le pivot de cadrage peut donc se déplacer dans la prévisualisation ; `DollRoot` n'est pas déplacé.
- Réinitialiser : restaure la pose de caméra et la position initiale du pivot.

## Bibliothèque manuelle

Dans `DollCreatorManager > Bibliothèque d'assets`, créer une entrée par asset et renseigner soi-même :

- ID stable et nom affiché ;
- miniature ;
- prefab ;
- catégorie et slot d'équipement ;
- bone d'attache pour les assets statiques ;
- cils : catégorie dédiée **Cils (onglet Yeux)** ; un seul style est équipé à la fois et l'asset est inclus dans les sauvegardes/presets.
- profil matériau et textures.

Les vêtements, hauts, bas et chaussures doivent utiliser un `SkinnedMeshRenderer` compatible avec les os du rig Doll. Les noms de bones du prefab doivent correspondre sans ambiguïté aux noms du squelette Doll. Le contrôle de configuration signale les bones absents ou ambigus.

Les meshes statiques restent adaptés aux accessoires qui s'attachent à un bone précis. L'ancienne `Robe1.prefab` est statique : elle ne suivra pas les morphologies tant qu'un prefab skinné compatible ne l'aura pas remplacée dans la bibliothèque.

## Sous-catégorie Cils dans l’onglet Yeux

Un sous-onglet **CILS** est créé automatiquement à côté de **RÉGLAGES** dans l’onglet Yeux. Il affiche la catégorie **Cils** de la bibliothèque d'assets ; les réglages de paupières existants restent disponibles dans l'autre sous-onglet.

Ajoute les prefabs de cils dans **DollCreatorManager > Bibliothèque d’assets > Cils**, avec un ID stable, une miniature et un prefab. Pour un asset statique, règle son bone d'attache sur un os du visage adapté (`head` ou `eyelid_upper_l`). Le slot Eyelashes est unique : équiper un nouveau modèle remplace le précédent. Le choix est enregistré dans les sauvegardes et les presets, et donc transmis aux Dolls ragdoll générées.

## Matériaux et textures

Créer les assets `.mat` manuellement dans Unity, puis choisir le shader dans l'Inspector :

- vêtements, chaussures et accessoires : `Doll/MultiColor Lit` ;
- cheveux : `Doll/Hair Lit`.

Chaque entrée d'inventaire possède son propre profil et ses propres références de textures. Les textures ne sont pas créées par le Creator.

| Texture | Import Unity |
|---|---|
| BaseColor | sRGB activé |
| ColorMaskXYZ | sRGB désactivé |
| Normal | Texture Type = Normal Map |
| Roughness | sRGB désactivé |
| Metallic | sRGB désactivé |
| AO | sRGB désactivé |

Les textures doivent utiliser les mêmes UV.

### Masque XYZ gris

- Noir (0) = Z.
- Gris moyen (0,5) = Y.
- Blanc (1) = X.
- `Grayscale Transition` règle la largeur du fondu entre les zones ; `Grayscale Band Width` règle la tolérance autour du noir et du blanc.

### Masque RGB

- Rouge = X.
- Vert = Y.
- Bleu = Z.
- Les canaux peuvent contenir des valeurs intermédiaires et se mélanger. Si leur somme dépasse 1, les poids sont normalisés.

Les options Enable X/Y/Z désactivent une zone. Keep Original X/Y/Z conserve la BaseColor originale pour la zone correspondante. Les zones sans masque gardent la BaseColor.

URP utilise Smoothness : le shader calcule `Smoothness = 1 - Roughness`.

### Cheveux

Le shader `Doll/Hair Lit` applique une teinte, un dégradé racines-pointes basé sur `UV.y`, une normal map, la rugosité, le métallique, l'AO et un alpha cutoff. Les réglages de cheveux restent indépendants des zones XYZ des vêtements.

### Contrôle des imports

Dans l'Inspector du manager, **Vérifier les réglages d'import des textures** affiche les réglages sRGB / Normal Map. Le rapport ne change aucun réglage automatiquement.

## Couleurs dans l'interface

Sur le titre existant de la roue vêtements/accessoires :

- clic gauche : passer de X à Y à Z ;
- clic droit : basculer entre palette globale et couleur de l'asset sélectionné.

Sur le titre de la roue cheveux, clic droit bascule entre la palette cheveux globale et l'override de la coiffure sélectionnée. Le mode courant est affiché dans le titre existant.

Les couleurs sont appliquées avec `MaterialPropertyBlock` : elles ne modifient pas les assets `.mat` partagés. Si un matériau standard est utilisé sans shader Doll, une teinte uniforme de compatibilité reste possible, mais pas trois zones indépendantes.

## Nomenclature cible du rig

Le profil morphologique et le générateur de ragdoll ciblent cette hiérarchie. Les suffixes `_l` et `_r` indiquent gauche et droite ; les noms ne contiennent pas de points.

```text
root
└── pelvis
    ├── spine_01
    │   └── spine_02
    │       ├── neck
    │       │   └── head
    │       │       ├── eye_l / eye_r
    │       │       ├── eyelid_upper_l/r, eyelid_lower_l/r
    │       │       ├── eyebrow_l/r, ear_l/r
    │       │       ├── jaw_l, jaw_r
    │       │       ├── nose
    │       │       │   └── nose_tip
    │       │       ├── cheek_l/r
    │       │       ├── lip_upper_l/r, lip_lower_l/r
    │       │       ├── mouth_corner_l/r
    │       │       ├── chin, forehead
    │       │       └── eye_corner_in_r, eye_corner_out_r
    │       ├── clavicle_l → shoulder_l → upperarm_l → forearm_l → hand_l
    │       └── clavicle_r → shoulder_r → upperarm_r → forearm_r → hand_r
    ├── thigh_l → calf_l → foot_l → toe_l
    └── thigh_r → calf_r → foot_r → toe_r
```

Les bones des coins d'yeux confirmés dans la conversation sont uniquement `eye_corner_in_r` et `eye_corner_out_r`; aucun coin gauche n'est supposé. Les bones faciaux doivent être pondérés sur les vertices correspondants pour déformer le mesh. Les os de contrôle non pondérés peuvent servir à déplacer une branche mais ne déformeront pas directement la peau.

Les sliders de volume de l'abdomen et de la poitrine restent désactivés : cette hiérarchie n'ajoute pas les bones auxiliaires `cc_doll_abdomen` / `cc_doll_chest`. Les fichiers FBX/prefab actuels peuvent encore contenir l'ancien rig ; réimporte le Doll avec cette nomenclature pour activer les nouveaux sliders.

## Sauvegarde / import / export

La fiche JSON version 2 contient : ID et nom du personnage, sliders du rig, assets équipés, palette globale, overrides couleur par asset et couleur de cheveux.

- **Sauvegarder** met à jour la fiche courante.
- **Enregistrer comme nouveau** crée une nouvelle fiche avec un nouvel ID.
- **Charger une sauvegarde locale**, **Importer JSON** et **Exporter JSON** sont disponibles dans l'Inspector du manager en Play Mode.

Le JSON référence les assets par leur ID : il ne contient pas les meshes, prefabs, miniatures ou textures. Le projet qui importe la fiche doit posséder les mêmes assets et les mêmes IDs dans sa bibliothèque manuelle.

## Limites connues de cette livraison

- La bibliothèque fournie ne contient qu'une robe et aucun prefab de cheveux/accessoires supplémentaire ; aucun asset utilisateur n'a été inventé.
- L'ancienne robe est un mesh statique : elle ne suit pas le rig Doll.
- Les cibles peau et iris sont résolues automatiquement au démarrage : `Doll` / matériau 0 pour `skin`, `Doll.001` / matériau 2 pour `eyes`, propriété `_BaseColor`. La résolution exige un seul `SkinnedMeshRenderer` portant exactement le nom attendu et vérifie l'index matériau ainsi que la propriété shader ; les anomalies sont signalées dans la Console. Les références de sous-objets ne sont pas sérialisées dans la scène.
- Le rig facial `DEF_*` doit être réalisé et pondéré dans Blender.
- Le ZIP source ne contient pas `ProjectSettings` ni `Packages/manifest.json`. La compilation Unity/URP et les tests Play Mode finaux doivent donc être vérifiés dans le projet Unity d'origine. Les scripts, la scène et les shaders ont fait l'objet de contrôles statiques, mais pas d'une compilation par Unity dans cet environnement.


## Générateur de Dolls ragdoll dans le Creator

Pour créer des Dolls physiques dispersées au pied des murs :

1. Dans la hiérarchie, choisir **GameObject > Doll Creator > Create Ragdoll Generator Empty**.
2. Placer l'Empty au centre de la zone à scanner. Le cercle rouge visible en Scene View représente son rayon de détection.
3. Le composant utilise le rig du Doll courant du `DollCreatorManager`, puis choisit une apparence au hasard dans le pool de presets (morphologie, couleurs et équipements). Tu peux remplacer la source du rig dans `Doll Source`, ou renseigner un prefab dans `Doll Prefab`.
4. Vérifier que le sol et les murs possèdent des **Colliders** actifs. Les objets de décor ne sont ni déplacés ni modifiés par le générateur.
5. Lancer la scène : le générateur échantillonne le disque autour de l'Empty, repère les surfaces de sol et les surfaces murales, estime la longueur totale des jonctions et calcule le nombre de Dolls avec `Dolls Per Meter`.

Chaque lancement utilise une seed aléatoire (visible dans `Last Used Seed`). Les clones reçoivent des Rigidbody, des Capsule/Sphere Colliders et des Configurable Joints sur les bones du rig Doll ; les scripts d'animation/contrôle des copies sont désactivés. Les corps restent des objets physiques dynamiques. Le conteneur `Generated Doll Ragdolls (Runtime)` ne contient que les clones créés par ce générateur : `Clear Generated Dolls` et une nouvelle génération n'affectent pas le sol, les murs ni les autres objets de la scène.

Réglages principaux : `Scan Radius`, `Sample Spacing`, `Wall Probe Distance`, `Dolls Per Meter`, `Maximum Dolls`, `Wall Gap`, `Drop Height` et `Random Yaw Degrees`. Si aucune jonction n'est détectée, vérifier les Colliders et les Layer Masks. La position finale assise/affaissée dépend de la simulation physique et des collisions de la scène ; les paramètres de chute et les limites de joints pourront être affinés après le premier test Play Mode.


## Onglet Presets et pool d'apparences

Un onglet **PRESETS** est ajouté automatiquement à la rangée d'onglets du Creator.

- Le pool démarre avec un preset `Default Doll` si aucun personnage n'a encore été sauvegardé.
- Le bouton **AJOUTER AU POOL** enregistre une nouvelle fiche à partir de la Doll actuellement affichée. Le champ de nom au-dessus permet de nommer le preset.
- **Confirmer et sauvegarder** / **Confirmer et commencer** enregistrent la Doll terminée comme nouvelle fiche. Charger un preset ne modifie jamais la fiche source : les changements produisent une entrée distincte.
- Cliquer sur une fiche du pool la charge comme modèle : la validation crée une nouvelle fiche et ne remplace jamais le preset d'origine.
- Les fiches restent au format JSON existant et sont stockées dans `Application.persistentDataPath/DollCreatorStandalone/Characters`. Ce sont des références d'IDs d'assets, des valeurs morphologiques et des couleurs ; le projet qui recharge le JSON doit toujours posséder les prefabs référencés dans sa bibliothèque.
- Le générateur ragdoll choisit un preset aléatoire pour chaque clone et applique ses morphs, couleurs et équipements avant de construire le ragdoll. Les clones générés ne sont jamais ajoutés au pool.

Le pool est commun aux sauvegardes de personnages du Creator : sauvegarder un personnage le rend disponible comme preset sans créer un second format de fichier.
