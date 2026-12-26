#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class SpinosaurusPortalSceneSetup
{
    const string ScenePath = "Assets/Scenes/MainScene.unity";
    const string ModelPath = "Assets/Main Models/spinosaurus/source/scene.gltf";
    const string ControllerPath = "Assets/Main Models/spinosaurus/SpinosaurusPortal.controller";
    const string HabitatPath = "Assets/Materials/SpinosaurusRiverHabitat.mat";

    static SpinosaurusPortalSceneSetup()
    {
        EditorSceneManager.sceneOpened += SceneOpened;
        EditorApplication.delayCall += TrySetup;
    }

    [MenuItem("Tools/Forgotten Past/Setup Spinosaurus Portal")]
    static void MenuSetup() { TrySetup(); }
    static void SceneOpened(Scene scene, OpenSceneMode mode) { if (scene.path == ScenePath) EditorApplication.delayCall += TrySetup; }

    static void TrySetup()
    {
        if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded || scene.path != ScenePath) return;
        PortalSequenceManager manager = Object.FindFirstObjectByType<PortalSequenceManager>();
        if (manager == null || manager.portalRoot == null) return;
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>().ToArray();
        if (model == null || clips.Length == 0) return;
        AnimatorController controller = BuildController(clips);
        if (controller == null) return;

        PortalSpinosaurusWalk walker = manager.portalRoot.GetComponentInChildren<PortalSpinosaurusWalk>(true);
        if (walker == null)
        {
            GameObject actor = PrefabUtility.InstantiatePrefab(model, scene) as GameObject;
            if (actor == null) { Debug.LogError("Could not instantiate Spinosaurus glTF model."); return; }
            actor.name = "Spinosaurus_Portal_Actor";
            actor.transform.SetParent(manager.portalRoot, false);
            actor.transform.localPosition = Vector3.zero;
            actor.transform.localRotation = Quaternion.identity;
            actor.transform.localScale = Vector3.one * 0.08f;
            SetLayer(actor, 7);
            Animator animator = actor.GetComponentInChildren<Animator>(true);
            if (animator == null) animator = actor.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            EnsureTargetCollider(actor);
            walker = actor.AddComponent<PortalSpinosaurusWalk>();
            actor.SetActive(false);
            Undo.RegisterCreatedObjectUndo(actor, "Add Spinosaurus portal actor");
        }
        else
        {
            Animator animator = walker.GetComponentInChildren<Animator>(true);
            if (animator == null) animator = walker.gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            EnsureTargetCollider(walker.gameObject);
        }

        Transform window = FindChild(manager.portalRoot, "Portal Window");
        SerializedObject walk = new SerializedObject(walker);
        Ref(walk, "portalWindow", window);
        Ref(walk, "portalRoot", manager.portalRoot);
        Ref(walk, "doorScript", manager.doorController);
        Ref(walk, "walkingClip", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Spinosaurus_Heavy_Footsteps.wav"));
        walk.ApplyModifiedPropertiesWithoutUndo();
        walker.enabled = false;

        Transform sphere = FindChild(manager.portalRoot, "Sphere");
        Renderer habitatRenderer = sphere != null ? sphere.GetComponent<Renderer>() : manager.portalRoot.GetComponentInChildren<Renderer>(true);
        Material river = CreateHabitatMaterial();
        SerializedObject sequence = new SerializedObject(manager);
        Ref(sequence, "spinosaurusWalkScript", walker);
        Ref(sequence, "portalHabitatRenderer", habitatRenderer);
        Ref(sequence, "mammothEnvironmentMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/PortalWorld_Mat.mat"));
        Ref(sequence, "spinosaurusHabitatMaterial", river);
        Ref(sequence, "spinosaurusCallClip", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Spinosaurus_Call_Original.wav"));
        Ref(sequence, "mammothNameSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI_Figma/Top panel/Name_bar.png"));
        Ref(sequence, "spinosaurusNameSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI_Figma/Top panel/Spinosaurus Name.png"));
        GameObject creaturePage = FindSceneObject("Page_Creatures", scene);
        GameObject interactionPage = FindSceneObject("Page_Interaction", scene);
        SetObjectArray(sequence, "animalNameLabels", new Object[]
        {
            FindChild(creaturePage != null ? creaturePage.transform : null, "Top")?.GetComponent<UnityEngine.UI.Image>(),
            FindChild(interactionPage != null ? interactionPage.transform : null, "Top")?.GetComponent<UnityEngine.UI.Image>()
        });
        sequence.ApplyModifiedPropertiesWithoutUndo();

        SetupSpinosaurusInteractions(walker);
        SetupSpinosaurusInfoPanel(walker);

        EditorUtility.SetDirty(manager);
        EditorUtility.SetDirty(walker);
        if (habitatRenderer != null) EditorUtility.SetDirty(habitatRenderer);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Spinosaurus portal setup complete: animal, animation, habitat, call and footsteps connected.", manager);
    }

    static AnimatorController BuildController(AnimationClip[] clips)
    {
        string[] names =
        {
            "stand", "walk", "walk_slow", "stand_agressive_growl", "stand_agressive_to_walkF", "feed_idle1",
            "Bosspoint1_attackB3_start", "Bosspoint1_attackB3_", "Bosspoint1_attackB3_finish",
            "angry_movement", "angry_movement1", "angry_movement_hit1", "bosspoint1_attackB2_hit", "squawk", "bosspoint1_attackB2_finish",
            "walk_agress_hit_headC"
        };
        var byName = clips.GroupBy(c => c.name).ToDictionary(g => g.Key, g => g.First());
        if (names.Any(name => !byName.ContainsKey(name))) return null;
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState child in machine.states.ToArray()) machine.RemoveState(child.state);
        AnimatorState idle = null;
        foreach (string name in names)
        {
            AnimationClip clip = byName[name];
            if (name == "stand" || name == "walk" || name == "walk_slow" || name == "walk_agress_hit_headC")
            {
                try { AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime = true; AnimationUtility.SetAnimationClipSettings(clip, settings); }
                catch { }
            }
            AnimatorState state = machine.AddState(name);
            state.motion = clip;
            if (name == "stand") idle = state;
        }
        if (idle != null) machine.defaultState = idle;
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    static Material CreateHabitatMaterial()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(HabitatPath);
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Texture");
        if (shader == null) return material;
        bool create = material == null;
        if (create) material = new Material(shader);
        material.shader = shader;
        material.name = "SpinosaurusRiverHabitat";
        Texture panorama = AssetDatabase.LoadAssetAtPath<Texture>("Assets/Materials/river_rocks_4k.exr");
        if (panorama != null)
        {
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", panorama);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", panorama);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
            if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", Color.white);
            material.EnableKeyword("_EMISSION");
        }
        if (create) AssetDatabase.CreateAsset(material, HabitatPath); else EditorUtility.SetDirty(material);
        return material;
    }

    static void Ref(SerializedObject obj, string name, Object value)
    {
        SerializedProperty property = obj.FindProperty(name);
        if (property != null) property.objectReferenceValue = value;
    }

    static void SetObjectArray(SerializedObject obj, string name, Object[] values)
    {
        SerializedProperty property = obj.FindProperty(name);
        if (property == null || !property.isArray) return;
        property.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    static void SetupSpinosaurusInteractions(PortalSpinosaurusWalk walker)
    {
        Scene scene = walker.gameObject.scene;
        GameObject feedObject = FindSceneObject("Feed_btn", scene);
        GameObject zoomOutObject = FindSceneObject("Zoom out", scene);
        GameObject zoomInObject = FindSceneObject("Zoom In", scene);
        if (feedObject == null || zoomOutObject == null || zoomInObject == null) return;

        SpinosaurusInteractionController interaction = feedObject.GetComponent<SpinosaurusInteractionController>();
        if (interaction == null) interaction = Undo.AddComponent<SpinosaurusInteractionController>(feedObject);
        Transform reactionAudioTransform = walker.transform.Find("Spinosaurus Reaction Audio");
        if (reactionAudioTransform == null)
        {
            GameObject audioObject = new GameObject("Spinosaurus Reaction Audio");
            Undo.RegisterCreatedObjectUndo(audioObject, "Add Spinosaurus reaction audio source");
            audioObject.transform.SetParent(walker.transform, false);
            reactionAudioTransform = audioObject.transform;
        }
        AudioSource reactionAudio = reactionAudioTransform.GetComponent<AudioSource>();
        if (reactionAudio == null) reactionAudio = Undo.AddComponent<AudioSource>(reactionAudioTransform.gameObject);
        reactionAudio.playOnAwake = false;
        reactionAudio.loop = false;
        reactionAudio.spatialBlend = 1f;
        reactionAudio.rolloffMode = AudioRolloffMode.Logarithmic;
        reactionAudio.minDistance = 2f;
        reactionAudio.maxDistance = 24f;
        reactionAudio.volume = 1f;
        SerializedObject setup = new SerializedObject(interaction);
        Ref(setup, "spinosaurus", walker);
        Ref(setup, "feedButtonImage", feedObject.GetComponent<UnityEngine.UI.Image>());
        Ref(setup, "fishSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI_Figma/Buttons/Fish.png"));
        Ref(setup, "zoomOutButton", zoomOutObject.GetComponent<UnityEngine.UI.Button>());
        Ref(setup, "zoomInButton", zoomInObject.GetComponent<UnityEngine.UI.Button>());
        Ref(setup, "mammothFeedDrag", feedObject.GetComponent<FeedDragToMammoth>());
        MammothScaleToggle mammothScale = Object.FindObjectsByType<MammothScaleToggle>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(x => x.gameObject.scene == scene);
        Ref(setup, "mammothScaleToggle", mammothScale);
        Ref(setup, "feedingClip", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Mammoth_Graze_Chew.wav"));
        Ref(setup, "reactionAudioSource", reactionAudio);
        SetObjectArray(setup, "reactionClips", new Object[]
        {
            AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Mammoth_TuskJab.wav"),
            AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Spinosaurus_Call_Original.wav"),
            AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Mammoth_FootStomp.wav"),
            AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Spinosaurus_Call_Original.wav"),
            AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Mammoth_TuskSweep.wav"),
            AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Spinosaurus_Call_Original.wav")
        });
        Ref(setup, "reactionPanel", FindSceneObject("Interaction Frame", scene));
        Ref(setup, "reactionOpenButton", FindSceneObject("Reaction_btn", scene)?.GetComponent<UnityEngine.UI.Button>());
        SetObjectArray(setup, "reactionOptions", new Object[]
        {
            FindSceneObject("foot stomp", scene), FindSceneObject("tusk jab", scene), FindSceneObject("tusk sweep", scene),
            FindSceneObject("cuddle", scene), FindSceneObject("sleep", scene), FindSceneObject("poop", scene)
        });
        SetObjectArray(setup, "spinosaurusReactionSprites", new Object[]
        {
            AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI_Figma/Interactions/Attack.png"),
            AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI_Figma/Interactions/Angry.png"),
            AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI_Figma/Interactions/Hit.png"),
            AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI_Figma/Interactions/Combat.png"),
            AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI_Figma/Interactions/Destroy.png"),
            AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI_Figma/Interactions/silly.png")
        });
        setup.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(interaction);
    }

    static void SetupSpinosaurusInfoPanel(PortalSpinosaurusWalk walker)
    {
        SpinosaurusInfoPanelController info = walker.GetComponent<SpinosaurusInfoPanelController>();
        if (info == null) info = Undo.AddComponent<SpinosaurusInfoPanelController>(walker.gameObject);
        SerializedObject setup = new SerializedObject(info);
        Ref(setup, "spinosaurus", walker);
        Ref(setup, "info3Texture", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI_Figma/Information Panel/info 3.png"));
        Ref(setup, "info4Texture", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI_Figma/Information Panel/info 4.png"));
        Ref(setup, "moreTexture", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI_Figma/Information Panel/more.png"));
        Ref(setup, "moreClickAudio", AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/506054__mellau__button-click-1.wav"));
        setup.FindProperty("moreClickVolume").floatValue = 0.45f;
        setup.FindProperty("longPressDuration").floatValue = 0.55f;
        setup.FindProperty("worldUnitsPerPixel").floatValue = 0.0008f;
        setup.FindProperty("panelGap").floatValue = 0.08f;
        setup.FindProperty("panelClearance").floatValue = 0.12f;
        setup.FindProperty("panelHeightOffset").floatValue = 0.18f;
        setup.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(info);
    }

    static void EnsureTargetCollider(GameObject actor)
    {
        BoxCollider target = actor.GetComponent<BoxCollider>();
        if (target == null) target = Undo.AddComponent<BoxCollider>(actor);
        Renderer[] renderers = actor.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return;
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        Vector3 scale = actor.transform.lossyScale;
        target.center = actor.transform.InverseTransformPoint(bounds.center);
        target.size = new Vector3(
            bounds.size.x / Mathf.Max(0.001f, Mathf.Abs(scale.x)),
            bounds.size.y / Mathf.Max(0.001f, Mathf.Abs(scale.y)),
            bounds.size.z / Mathf.Max(0.001f, Mathf.Abs(scale.z)));
        target.isTrigger = false;
        EditorUtility.SetDirty(target);
    }

    static GameObject FindSceneObject(string objectName, Scene scene)
    {
        Transform[] transforms = Resources.FindObjectsOfTypeAll<Transform>();
        for (int i = 0; i < transforms.Length; i++)
            if (transforms[i].name == objectName && transforms[i].gameObject.scene == scene)
                return transforms[i].gameObject;
        return null;
    }
    static Transform FindChild(Transform root, string name)
    {
        if (root == null) return null;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true)) if (child.name == name) return child;
        return null;
    }
    static void SetLayer(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform child in go.transform) SetLayer(child.gameObject, layer);
    }
}
#endif
