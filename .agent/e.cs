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

await GameServices.Get<IGameState>().StartGame(0, true); var v = GameServices.Get<IVehicleFactory>().GetServiceVehicle(RescueCity.Core.Role.Fire); GameServices.Get<IPlayer>().EnterVehicle(v); v.Controls = new VehicleControls{ throttle = 1 }; await Awaitable.WaitForSecondsAsync(2.5f); v.SirenOn = true; return await Shot.Take("firetruck-driving") + " speed=" + v.SpeedKmh;
