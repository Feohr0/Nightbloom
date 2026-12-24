using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>Seçili Animator Controller'a eksik savaş parametrelerini ekler.</summary>
public static class CombatAnimatorSetup
{
    [MenuItem("Tools/Savaş Parametrelerini Ekle")]
    static void AddParameters()
    {
        var controller = Selection.activeObject as AnimatorController;
        if (controller == null)
        {
            Debug.LogWarning("Önce Project penceresinde oyuncunun Animator Controller'ını seç.");
            return;
        }

        Add(controller, "AttackIndex", AnimatorControllerParameterType.Int);
        Add(controller, "isAttacking", AnimatorControllerParameterType.Trigger);
        Add(controller, "AttackSpeed", AnimatorControllerParameterType.Float, 1f);
        Add(controller, "Parry", AnimatorControllerParameterType.Trigger);
        Add(controller, "ParrySuccess", AnimatorControllerParameterType.Trigger);
        Add(controller, "Parrying", AnimatorControllerParameterType.Bool);

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
    }

    static void Add(AnimatorController c, string name, AnimatorControllerParameterType type, float defaultFloat = 0f)
    {
        if (c.parameters.Any(p => p.name == name)) return;
        c.AddParameter(new AnimatorControllerParameter { name = name, type = type, defaultFloat = defaultFloat });
        Debug.Log("Parametre eklendi: " + name);
    }
}
