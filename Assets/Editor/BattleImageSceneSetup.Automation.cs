using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static partial class BattleImageSceneSetup
{
    const string Request = "Library/BattleImageStage.request";

    [InitializeOnLoadMethod]
    static void InitializeAutomation()
    {
        EditorApplication.update -= PollRequest;
        EditorApplication.update += PollRequest;
        EditorApplication.update -= PollPlayCheck;
        EditorApplication.update += PollPlayCheck;
        EditorApplication.update -= PollStreetCheck;
        EditorApplication.update += PollStreetCheck;
    }

    static void PollRequest()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(Request))
            return;
        string command;
        try
        {
            command = File.ReadAllText(Request).Trim();
            File.Delete(Request);
        }
        catch (IOException)
        {
            return;
        }
        Directory.CreateDirectory(Output);
        try
        {
            if (command == "create")
                Create();
            else if (command == "validate")
                ValidateSaved();
            else if (command == "finish")
                FinishSetup();
            else if (command == "playcheck")
                BeginPlayCheck();
            else if (command == "street-create")
                CreateStreet();
            else if (command == "street-update")
                UpdateStreet();
            else if (command == "street-check")
                BeginStreetCheck();
            else
                throw new ArgumentException("Unknown image-stage command: " + command);
            File.WriteAllText(Output + "/Command.txt", "PASS " + command);
        }
        catch (Exception exception)
        {
            File.WriteAllText(Output + "/Command.txt", exception.ToString());
            Debug.LogException(exception);
        }
    }
}
