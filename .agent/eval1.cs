using System.Threading.Tasks;
using UnityEngine;
using RescueCity.Contracts;
public static class Shot {
  public static async Task<string> Take(string name) {
    await Awaitable.EndOfFrameAsync();
    var tex = ScreenCapture.CaptureScreenshotAsTexture();
    var path = System.IO.Path.GetFullPath("Logs/shots/integration-" + name + ".png");
    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
    System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
    Object.Destroy(tex);
    return path + " " + Screen.width + "x" + Screen.height;
  }
}

return await Shot.Take("title");
