using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using Fika.Core.Main.FreeCamera;
using UnityEngine;

namespace SainFikaDev;

// Use the observer's game camera so Factory's culling, lighting and post-processing
// follow the subject exactly as they do for a human spectator.
public sealed class TrialCamera : MonoBehaviour
{
    private Camera view;
    private FreeCameraController spectator;
    private Transform subject;
    private bool actor, entered, cullingChanged;
    private Vector3 doorCenter, doorPosition;
    private Texture2D pixels;
    private StreamWriter times;
    private string directory;
    private float duration;

    internal void StartClip(Transform target, bool bot, string folder, float seconds)
    {
        subject = target;
        actor = bot;
        directory = folder;
        duration = seconds;
        spectator = FindObjectOfType<FreeCameraController>();
        if (spectator == null || spectator.CameraMain == null) throw new InvalidOperationException("Fika spectator camera unavailable");
        view = spectator.CameraMain;
        if (!spectator.IsScriptActive)
        {
            spectator.ToggleCamera();
            entered = true;
        }
        spectator.DisableAllCullingObjects();
        cullingChanged = true;
        if (!actor) FrameDoor();
        Directory.CreateDirectory(folder);
        times = new StreamWriter(Path.Combine(folder, "frames.csv"));
        times.WriteLine("frame,utc,elapsedSeconds,unityFrame");
        pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        Camera.onPreCull += Place;
        StartCoroutine(Record());
    }

    private static float Room(Vector3 point, Vector3 dir)
    {
        return Physics.Raycast(point + dir * .28f, dir, out var hit, 3f, ~0,
            QueryTriggerInteraction.Ignore) ? Mathf.Max(.55f, hit.distance - .18f) : 2.8f;
    }

    private void FrameDoor()
    {
        var panels = subject.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger
            && c.bounds.size.y > 1f && c.bounds.size.y < 3.8f).OrderBy(c => c.bounds.size.sqrMagnitude);
        var panel = panels.FirstOrDefault();
        var bounds = panel == null ? new Bounds(subject.position, new Vector3(.9f,2,.15f)) : panel.bounds;
        doorCenter = bounds.center;
        Vector3 normal = bounds.size.x < bounds.size.z ? Vector3.right : Vector3.forward;
        Vector3 side = Vector3.Cross(Vector3.up, normal);
        var angles = new[] {normal + side * .35f, -normal + side * .35f, normal - side * .35f, -normal - side * .35f};
        var direction = angles.Select(v => v.normalized).OrderByDescending(v => Room(doorCenter,v)).First();
        doorPosition = doorCenter + direction * Room(doorCenter,direction) + Vector3.up*.27f;
    }

    private void Place(Camera renderCamera)
    {
        if (subject == null || renderCamera != view) return;
        Vector3 aim = actor ? subject.position + Vector3.up * 1.15f : doorCenter;
        var backwards = Vector3.ProjectOnPlane(-subject.forward + subject.right * .24f, Vector3.up).normalized;
        var offset = (backwards + Vector3.up * .32f).normalized;
        view.transform.position = actor ? aim + offset * Room(aim,offset) : doorPosition;
        view.transform.LookAt(aim, Vector3.up);
    }

    private IEnumerator Record()
    {
        var endOfFrame = new WaitForEndOfFrame();
        float start = Time.realtimeSinceStartup;
        float next = 0;
        int frame = 0;
        while (subject != null && Time.realtimeSinceStartup - start < duration)
        {
            yield return endOfFrame;
            float elapsed = Time.realtimeSinceStartup - start;
            if (elapsed < next || times == null) continue;
            next = elapsed + .04f;
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = null;
                pixels.ReadPixels(new Rect(0,0,pixels.width,pixels.height),0,0,false);
                pixels.Apply(false);
            }
            finally { RenderTexture.active = previous; }
            File.WriteAllBytes(Path.Combine(directory, frame.ToString("D5")+".jpg"), pixels.EncodeToJPG(83));
            times.WriteLine(frame + "," + DateTime.UtcNow.ToString("o") + "," + elapsed.ToString("R",CultureInfo.InvariantCulture) + "," + Time.frameCount);
            frame++;
        }
        Stop();
    }

    internal void Stop()
    {
        Camera.onPreCull -= Place;
        times?.Dispose();
        times = null;
        if (spectator != null)
        {
            if (entered && spectator.IsScriptActive) spectator.ToggleCamera();
            else if (cullingChanged) spectator.EnableAllCullingObjects();
        }
        if (pixels != null) Destroy(pixels);
        Destroy(this);
    }
}
