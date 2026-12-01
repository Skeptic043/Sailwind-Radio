using System;
using System.Linq;
using SailwindRadio.UI;
using SailwindRadio.Physical;
using UnityEngine;

internal static class Program
{
    private static int checks;
    private static void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
    private static void Reset()
    {
        GameState.playing=true;GameState.currentlyLoading=GameState.justStarted=GameState.sleeping=GameState.inBed=GameState.inCursorMenu=false;
        GameState.loadingScenes=0;GameState.currentBoat=null;BoatCamera.on=false;Time.timeScale=1;Application.isFocused=true;Input.Escape=false;
        Refs.charController=new();Refs.ovrController=new();Refs.mouseCrosshair=new();Refs.observerMirror=new();
        Cursor.visible=false;Cursor.lockState=CursorLockMode.Locked;MouseLook.Enabled=true;
        GUILayout.Click=GUILayout.ToggleLabel=null;GUILayout.Labels.Clear();
        Screen.width = 1920;
        Screen.height = 1080;
        GPButtonInventorySlot.inventorySlots=Array.Empty<GPButtonInventorySlot>();
    }
    private static Transform Boat()
    {
        var root=new Transform(); root.Components.Add(typeof(BoatDamage),new BoatDamage()); root.Components.Add(typeof(SaveableObject),new SaveableObject());
        return new Transform{parent=root};
    }
    private static void Main()
    {
        Reset();var boatA=Boat();var boatB=Boat();var item=new ShipItem{currentActualBoat=boatA};
        var vessel=DeviceVessels.Resolve(item,false);
        Check(vessel.Known&&vessel.Root==boatA.parent,"native model normalized to stable root identity");
        GameState.currentBoat=boatB;
        Check(DeviceVessels.Resolve(item,true).Root==boatB.parent,"held or player-inventory device follows actual player boat over stale item association");
        GameState.currentBoat=null;
        Check(DeviceVessels.Resolve(item,true).Known&&DeviceVessels.Resolve(item,true).Root==null,"carried device becomes land association after disembark");
        var localHand=new GoPointer{HeldItem=item};
        var remoteMarker=new GoPointer();
        item.held=localHand;Check(DeviceVessels.IsPlayerOwned(item),"locally held item recognized");
        item.held=remoteMarker;Check(!DeviceVessels.IsPlayerOwned(item),"remotely held item with stand-in pointer is not player owned");
        item.held=null;
        GPButtonInventorySlot.inventorySlots=new[]{new GPButtonInventorySlot{currentItem=item}};
        Check(DeviceVessels.IsPlayerOwned(item),"native player inventory ownership recognized");
        GPButtonInventorySlot.inventorySlots=Array.Empty<GPButtonInventorySlot>();Check(!DeviceVessels.IsPlayerOwned(item),"unowned hidden item not assumed player inventory");
        var carrier=new ShipItem{currentActualBoat=boatB};var carrierBody=carrier.itemRigidbodyC;carrierBody.Item=carrier;
        item.itemRigidbodyC.Box=new Transform();item.itemRigidbodyC.Box.Components.Add(typeof(ItemRigidbody),carrierBody);
        Check(DeviceVessels.Resolve(item,false).Root==boatB.parent,"crate contents use carrier boat instead of own stale boat");
        carrier.held=new GoPointer{HeldItem=carrier};GameState.currentBoat=boatA;
        Check(DeviceVessels.Resolve(item,false).Root==boatA.parent,"held crate contents use player's current boat");
        carrier.held=null;item.itemRigidbodyC.Box.Components.Clear();Check(!DeviceVessels.Resolve(item,false).Known,"unresolved crate carrier is unknown not land");
        item.itemRigidbodyC.Box=null;item.currentActualBoat=null;
        Check(DeviceVessels.Resolve(item,false).Known&&DeviceVessels.Resolve(item,false).Root==null,"settled land device is known land");
        item.transform.parent=boatA;Check(!DeviceVessels.Resolve(item,false).Known,"partial embark association fails closed");
        item.transform.parent=null;GameState.currentlyLoading=true;Check(!DeviceVessels.Resolve(item,false).Known,"native load association is unknown");GameState.currentlyLoading=false;
        var knownA=new DeviceVessel(true,boatA.parent);var knownB=new DeviceVessel(true,boatB.parent);var land=new DeviceVessel(true,null);
        Check(DeviceVessels.CanConnect(knownA,knownA,new(),new(50)),"same vessel at50metres connects");
        Check(!DeviceVessels.CanConnect(knownA,knownA,new(),new(50.01f)),"same vessel beyond range disconnects");
        Check(!DeviceVessels.CanConnect(knownA,knownB,new(),new()),"different touching boats cannot connect");
        Check(DeviceVessels.CanConnect(land,land,new(),new(20)),"land housing devices connect in range");
        Check(!DeviceVessels.CanConnect(knownA,land,new(),new()),"land and boat never connect across gangway");
        Check(!DeviceVessels.CanConnect(new(false,null),land,new(),new()),"unknown association never becomes land match");
        Check(!DeviceVessels.CanConnect(land,land,new(float.NaN),new()),"invalid positions cannot connect");
        Check(RadioDevice.Center(1).z+RadioDevice.Size(1).z*.5f==0,"wall speaker back ends at native hook contact plane");
        Check(RadioDevice.Size(1).x==.14f&&RadioDevice.Size(1).y==.20f&&RadioDevice.Size(1).z==.12f,"satellite is compact surround size");
        Check(RadioDevice.Size(2).x==.367f&&RadioDevice.Size(2).y==.75f&&RadioDevice.Size(2).z==.4f,"normal speaker is narrower and taller");
        Check(RadioDevice.Size(3).x<1&&RadioDevice.Size(3).y<1&&RadioDevice.Size(3).z<1,"woofer fits within one metre cargo volume");
        Check(RadioDevice.Name(0)=="Radio"&&RadioDevice.Name(1)=="Small Speaker"&&RadioDevice.Name(2)=="Speaker"&&RadioDevice.Name(3)=="Turbo Wolfer","walnut names are unchanged");
        var templateNames=Enumerable.Range(0,16).Select(k=>RadioDevice.TemplateName(k,43040+k)).ToArray();
        Check(Enumerable.Range(0,4).All(k=>templateNames[k]=="Sailwind Radio item "+(43040+k)),"walnut templates keep their released object names");
        Check(Enumerable.Range(4,12).All(k=>templateNames[k]==RadioDevice.Name(k))&&templateNames[4]=="Al'Ankh Radio"&&templateNames[14]=="Emerald Speaker",
            "regional templates are named after their item, so gear menus show the name alone");
        Check(templateNames.Distinct().Count()==16,"no two device kinds share a template name");
        Check(RadioDevice.Name(5)=="Al'Ankh Small Speaker"&&RadioDevice.Name(10)=="Aestrin Speaker"&&RadioDevice.Name(15)=="Emerald Woofer"&&RadioDevice.Name(12)=="Emerald Radio",
            "regional names follow region and role");
        var wallMin=new Vector3(-.08f,0,-.13f);var wallMax=new Vector3(.08f,.18f,0);
        var wallCenter=RadioDevice.Center(SailwindRadio.DeviceRole.SmallSpeaker,wallMin,wallMax);
        Check(MathF.Abs(wallCenter.z+.065f)<.00001f&&MathF.Abs(wallCenter.y-.09f)<.00001f,"regional small speaker box keeps its back on the wall plane");
        var floorCenter=RadioDevice.Center(SailwindRadio.DeviceRole.Woofer,new Vector3(-.4f,0,-.4f),new Vector3(.4f,.9f,.4f));
        Check(MathF.Abs(floorCenter.z)<.00001f&&MathF.Abs(floorCenter.y-.45f)<.00001f,"regional floor device box centres on its bounds");
        var regionalSound=RadioDevice.SoundOrigin(wallMin,wallMax);
        Check(regionalSound.x==0&&MathF.Abs(regionalSound.y-.099f)<.00001f&&regionalSound.z==-.13f,"regional sound leaves the front face at 55 percent of the cabinet height");
        var hookRoot=new Transform{position=new Vector3(0,1,0)};
        var radioBody=new Rigidbody();
        var hookedRadio=new ShipItem{transform=hookRoot,nailed=true,itemRigidbodyC=new ItemRigidbody{Body=radioBody}};
        var hookController=new RadioItemController{transform=hookRoot,State=new SailwindRadio.RadioState{Kind=0},Height=RadioDevice.Size(0).y};
        var hangable=new HangableItem{transform=hookRoot};
        var hookCollider=new Collider();
        var hookBody=new ItemRigidbody();
        var hookJoint=new ConfigurableJoint{connectedBody=radioBody};
        hookBody.transform.Components.Add(typeof(ConfigurableJoint),hookJoint);
        hookCollider.transform.Components.Add(typeof(ShipItemLampHook),new ShipItemLampHook{transform=hookCollider.transform,itemRigidbodyC=hookBody});
        hangable.SetHook(hookCollider);
        hookRoot.Components.Add(typeof(ShipItem),hookedRadio);
        hookRoot.Components.Add(typeof(RadioItemController),hookController);
        hookRoot.Components.Add(typeof(HangableItem),hangable);
        RadioNativeHooks.PositionBelowHook(hangable);
        Check(MathF.Abs(hookRoot.position.y-(1-RadioDevice.Size(0).y))<.0001f,"radio hook meets cabinet top instead of base");
        RadioNativeHooks.Release(hookedRadio);
        Check(!hangable.IsHanging()&&hangable.Disconnects==1&&hookedRadio.nailed,
            "radio pickup releases native hook without changing hammer lock");
        Check(!hookedRadio.DisembarkRestricted&&hookedRadio.DisembarkChanges==2,
            "radio hook release undoes native stale disembark restriction");
        RadioNativeHooks.EnterInventory(hookedRadio);
        Check(hangable.Disconnects==1&&hookedRadio.DisembarkChanges==3&&!hookedRadio.DisembarkRestricted,
            "inventory callback after pickup cannot release hook twice or retain boat restriction");
        hangable.SetHook(hookCollider);hookController.State.Kind=1;
        RadioNativeHooks.Release(hookedRadio);
        Check(hangable.IsHanging()&&hangable.Disconnects==1,"speaker hook behavior remains native-owned");
        hookController.State.Kind=5;
        RadioNativeHooks.Release(hookedRadio);
        Check(hangable.IsHanging()&&hangable.Disconnects==1,"regional speaker hook behavior also remains native-owned");
        hookController.State.Kind=0;hangable.SetHook(null);hookRoot.position=new Vector3(0,2,0);
        RadioNativeHooks.PositionBelowHook(hangable);
        Check(hookRoot.position.y==2,"unhooked radio retains placement position");
        hangable.SetHook(hookCollider);hookJoint.connectedBody=new Rigidbody();
        RadioNativeHooks.RejectPhantomHook(hangable);
        Check(!hangable.IsHanging()&&hangable.Disconnects==1,"occupied hook marker is cleared without disconnecting another item's joint");
        hookRoot.position=new Vector3(0,2,0);hangable.SetHook(hookCollider);
        RadioNativeHooks.PositionBelowHook(hangable);
        Check(hookRoot.position.y==2&&!hangable.IsHanging(),"occupied hook cannot move radio to a phantom attachment");
        RadioNativeHooks.Release(hookedRadio);
        Check(hangable.Disconnects==1&&hookedRadio.DisembarkChanges==3,"phantom hook does not invoke native disconnect on absent joint");
        hookJoint.connectedBody=radioBody;hangable.SetHook(hookCollider);
        hangable.DisconnectJoint();
        Check(hookedRadio.DisembarkRestricted,"native unheld inventory path reproduces stale disembark restriction");
        RadioNativeHooks.EnterInventory(hookedRadio);
        Check(!hookedRadio.DisembarkRestricted&&hangable.Disconnects==2,
            "inventory callback clears native restriction when native ExitBoat already disconnected");
        var invalidHouse=new Collider{Tag="House"};
        var validHouse=new Collider{Tag="House"};
        validHouse.transform.Components.Add(typeof(SaveableObject),new SaveableObject());
        Check(!RadioNativeHooks.AllowHouseTrigger(hookedRadio,invalidHouse),"radio ignores malformed native House trigger");
        Check(RadioNativeHooks.AllowHouseTrigger(hookedRadio,validHouse),"valid House trigger still reaches native parent assignment");
        Check(RadioNativeHooks.AllowHouseTrigger(hookedRadio,new Collider{Tag="EmbarkCol"}),"boat embark trigger remains native-owned");
        Check(RadioNativeHooks.AllowHouseTrigger(new ShipItem(),invalidHouse),"ordinary vanilla donor item is unaffected");
        // Installed level24 PlayerNeedsUI PCParent and inventory_parent rotations, after
        // UpdateAnchor resets the UI root locally. The slots themselves have identity rotation.
        var pcParent=new System.Numerics.Quaternion(0,.840093613f,-.542441487f,0);
        var inventoryParent=new System.Numerics.Quaternion(-.707106829f,0,0,.707106829f);
        var slotBasis=System.Numerics.Quaternion.Multiply(pcParent,inventoryParent);
        var oldFront=System.Numerics.Vector3.Transform(-System.Numerics.Vector3.UnitZ,slotBasis);
        Check(oldFront.Z>.9f,"native yaw zero reproduces backwards-facing custom radio in inventory");
        var inventoryCorrection=System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY,RadioDevice.InventoryYaw*MathF.PI/180);
        var corrected=System.Numerics.Quaternion.Multiply(slotBasis,inventoryCorrection);
        var front=System.Numerics.Vector3.Transform(-System.Numerics.Vector3.UnitZ,corrected);
        var right=System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitX,corrected);
        var up=System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY,corrected);
        Check(front.Z<-.9f&&right.X>.99f&&up.Y>.9f,"native inventory correction faces camera with upright unmirrored controls");
        for(int kind=0;kind<4;kind++)Check(RadioDevice.SoundOrigin(kind).y>0.1f,"device sound originates above floor pivot");
        var visualState=new SailwindRadio.RadioState{Powered=true,Shuffle=true};
        Check(DeviceControlVisuals.IsLit(visualState,"power",false)&&!DeviceControlVisuals.IsLit(visualState,"playpause",false),"playing radio shows power but no pause light");
        visualState.Paused=true;Check(DeviceControlVisuals.IsLit(visualState,"power",false)&&DeviceControlVisuals.IsLit(visualState,"playpause",false),"pause keeps power light and illuminates pause");
        Check(DeviceControlVisuals.IsLit(visualState,"shuffle",false),"enabled shuffle remains indicated when paused");
        visualState.Powered=false;Check(!DeviceControlVisuals.IsLit(visualState,"power",false)&&!DeviceControlVisuals.IsLit(visualState,"shuffle",false)&&!DeviceControlVisuals.IsLit(visualState,"next",true),"power off extinguishes all state and momentary lights");
        visualState.Kind=3;visualState.SpeakerEnabled=true;Check(DeviceControlVisuals.IsLit(visualState,"power",false),"speaker uses its independent enabled state");
        visualState.SpeakerEnabled=false;Check(!DeviceControlVisuals.IsLit(visualState,"power",false),"disabled speaker power light extinguishes");
        visualState.Kind=15;visualState.SpeakerEnabled=true;Check(DeviceControlVisuals.IsLit(visualState,"power",false),"regional woofer lights from its own enabled state like walnut speakers");
        var nearSurface=new Collider{Closest=new(1.75f),transform=new Transform{position=new(2.05f)}};
        Check(RadioControlReach.Contains(new Transform(),nearSurface),"front control inside native reach stays open even when radio pivot is farther away");
        nearSurface.Closest=new(1.81f);Check(!RadioControlReach.Contains(new Transform(),nearSurface),"surface outside native reach closes menu");
        Check(!RadioControlReach.Contains(null,nearSurface),"destroyed activating pointer closes menu");
        foreach(string boundary in new[]{"focus","scenes","pause","camera","sleep","load","exit"})
        {
            Reset();using var menus=new RadioMenus();menus.ShowCollections(new RadioItemController(),Array.Empty<CollectionChoice>());
            Check(menus.IsOpen&&!Refs.charController.enabled&&!MouseLook.Enabled&&GameState.inCursorMenu,"menu acquires input and cursor");
            switch(boundary){case "focus":Application.isFocused=false;break;case "scenes":GameState.loadingScenes=1;break;
                case "pause":Time.timeScale=0;break;case "camera":BoatCamera.on=true;break;case "sleep":GameState.sleeping=true;break;
                case "load":GameState.currentlyLoading=true;break;case "exit":GameState.playing=false;break;}
            menus.Tick();Check(!menus.IsOpen,"menu closes at "+boundary);
            bool nativeOwner=boundary=="sleep"||boundary=="load"||boundary=="exit";
            Check(Refs.charController.enabled!=nativeOwner,"controller owner respected at "+boundary);
            if(!nativeOwner)Check(!GameState.inCursorMenu&&MouseLook.Enabled&&!Cursor.visible,"owned cursor restored at "+boundary);
        }
        Reset();using(var menus=new RadioMenus())
        {
            var radio=new RadioItemController();
            menus.ShowCollections(radio,new[]{new CollectionChoice("A","Ocean",true),new CollectionChoice("B","Local",false)});
            menus.Tick();Check(menus.IsOpen,"reachable collection menu stays open");
            GUILayout.ToggleLabel="Local";menus.Draw();GUILayout.ToggleLabel=null;
            menus.ShowCollections(radio,new[]{new CollectionChoice("A","Ocean",true),new CollectionChoice("B","Local",false)});
            Check(radio.Releases==1&&menus.CollectionRadio==radio,"scan refresh keeps same lease and collection target");
            string[] roots=null;menus.CollectionsChanged+=(target,selection)=>{Check(target==radio&&!menus.IsOpen,"apply closes before callback");roots=selection;};
            GUILayout.Click="Apply";menus.Draw();Check(roots.Length==2,"scan refresh preserves user checkbox edits");
            var spotify=new SailwindRadio.Audio.AudioApplication("Spotify",@"C:\Apps\Spotify.exe");
            SailwindRadio.Audio.AudioApplication chosen=null;bool chose=false;
            menus.ApplicationChosen+=(target,application)=>{Check(target==radio&&!menus.IsOpen,"application choice closes before callback");chosen=application;chose=true;};
            menus.ShowCollections(radio,Array.Empty<CollectionChoice>());menus.ShowApplications(null,new[]{spotify},null);
            GUILayout.Click="Spotify";menus.Draw();Check(chose&&chosen==spotify,"choosing an application reports it");
            chose=false;menus.ShowCollections(radio,Array.Empty<CollectionChoice>());menus.ShowApplications(spotify,new[]{spotify},null);
            GUILayout.Click="Back to music";menus.Draw();Check(chose&&chosen==null,"back to music reports no application");
            menus.ShowCollections(radio,Array.Empty<CollectionChoice>());radio.Destroyed=true;menus.Tick();
            Check(!menus.IsOpen,"destroyed collection target closes menu");
            radio=new RadioItemController();menus.ShowCollections(radio,Array.Empty<CollectionChoice>());radio.WithinMenuReach=false;menus.Tick();
            Check(!menus.IsOpen,"leaving native interaction reach closes collections");
            radio=new RadioItemController();menus.ShowCollections(radio,Array.Empty<CollectionChoice>());
            Input.Escape=true;menus.Tick();Check(!menus.IsOpen,"escape closes menu");Input.Escape=false;
            menus.ShowCollections(radio,Array.Empty<CollectionChoice>());
            Refs.charController=new(){enabled=false};Refs.ovrController=new(){enabled=false};menus.Close();
            Check(!Refs.charController.enabled&&!Refs.ovrController.enabled,"lease cannot enable replacement scene controllers");
        }
        Reset();
        {
            string longFolders = string.Join(" | ", Enumerable.Range(1, 12).Select(index =>
                $@"D:\Music library\Collection {index}\{new string('a', 65)}"));
            string editedFolders = longFolders + @" | E:\Sailing Music\New collection";
            float heard=0,saved=0;string folders="D:\\Music";int folderSaves=0,volumeSaves=0;
            var settings=new MenuSettings{MinimumAppVolume=1f,MaximumAppVolume=100f,GetAppVolume=()=>100f,HearAppVolume=value=>heard=value,
                SaveAppVolume=value=>{saved=value;volumeSaves++;},GetMusicFolders=()=>folders,SaveMusicFolders=value=>{folders=value;folderSaves++;},MusicFoldersHelp="help"};
            using var menus=new RadioMenus(settings);var radio=new RadioItemController();
            menus.ShowCollections(radio,Array.Empty<CollectionChoice>());menus.Draw();
            Check(GUILayout.Labels.Contains("Music folders")&&GUILayout.Labels.Contains("help")&&GUILayout.Labels.Contains("App volume 100%"),"menu shows music folders, their explanation and app volume");
            Check(GUILayout.WindowOptions.Any(option => option.Width == 440) &&
                GUILayout.WindowOptions.Any(option => option.Height == 520), "menu caps the window size explicitly");
            menus.Close();Check(volumeSaves==0&&folderSaves==0,"closing an unchanged menu writes nothing");
            menus.ShowCollections(radio,Array.Empty<CollectionChoice>());GUILayout.Slider=42.4f;menus.Draw();
            Check(heard==42&&volumeSaves==0,"moving the slider is heard at once in whole percent but not saved yet");
            menus.Close();Check(volumeSaves==1&&saved==42,"the app volume is saved once when the menu closes");
            folders = longFolders;
            menus.ShowCollections(radio, Array.Empty<CollectionChoice>());
            Screen.width = 400;
            Screen.height = 360;
            GUILayout.Field = editedFolders;
            menus.Draw();
            Check(GUILayout.WindowOptions.Any(option => option.Width == 376) &&
                GUILayout.WindowOptions.Any(option => option.Height == 336), "open menu follows smaller screen dimensions");
            Check(GUILayout.FieldValue == longFolders && GUILayout.FieldOptions.Any(option => option.Width is > 0 and < 376),
                "folder editor receives the full setting and fits inside the window");
            GUILayout.Click = "Close";
            menus.Draw();
            Check(folderSaves == 0 && folders == longFolders && !menus.IsOpen, "Close discards a long folder edit");

            menus.ShowCollections(radio, Array.Empty<CollectionChoice>());
            GUILayout.Field = editedFolders;
            menus.Draw();
            GUILayout.Click = "Apply";
            menus.Draw();
            Check(folderSaves == 1 && folders == editedFolders && !menus.IsOpen, "Apply saves the entire edited folder string verbatim");
        }
        Reset();
        {
            var hidden = new System.Collections.Generic.List<string>();
            var discord = new SailwindRadio.Audio.AudioApplication("Discord", @"C:\Apps\Discord.exe");
            var spotify = new SailwindRadio.Audio.AudioApplication("Spotify", @"C:\Apps\Spotify.exe");
            SailwindRadio.Audio.AudioApplication hiddenApp = null;
            string restored = null;
            var settings = new MenuSettings
            {
                GetExcludedApps = () => hidden,
                ExcludeApp = app => { hiddenApp = app; hidden.Add("Discord.exe"); },
                RestoreExcludedApp = entry => { restored = entry; hidden.Remove(entry); },
            };
            using var menus = new RadioMenus(settings);
            var radio = new RadioItemController();
            menus.ShowCollections(radio, Array.Empty<CollectionChoice>());
            menus.ShowApplications(null, new[] { discord, spotify }, null);
            GUILayout.Click = "Hide";
            menus.Draw();
            Check(hiddenApp == discord && menus.IsOpen, "hiding an app invokes callback and keeps the menu open");
            // Hidden apps stay collapsed until the player expands them.
            GUILayout.Labels.Clear();
            menus.Draw();
            Check(!GUILayout.Labels.Contains("Discord.exe"), "hidden apps stay tucked away while collapsed");
            GUILayout.Click = "Show hidden apps (1)";
            menus.Draw();
            GUILayout.Labels.Clear();
            GUILayout.Click = "Show";
            menus.Draw();
            Check(GUILayout.Labels.Contains("Discord.exe") && restored == "Discord.exe" && menus.IsOpen,
                "expanding hidden apps reveals excluded entries and restores them on Show");
            // Back to music must never offer a Hide button.
            hiddenApp = null;
            menus.ShowApplications(spotify, new[] { spotify }, null);
            GUILayout.Click = "Hide";
            menus.Draw();
            Check(hiddenApp == null && menus.IsOpen, "Back to music cannot be excluded");
        }
        Reset();Refs.charController.enabled=false;using(var menus=new RadioMenus()){menus.ShowCollections(new RadioItemController(),Array.Empty<CollectionChoice>());Check(!menus.IsOpen,"another native control owner prevents menu acquisition");}
        Reset();using(var menus=new RadioMenus()){menus.ShowCollections(new RadioItemController(),Array.Empty<CollectionChoice>());menus.Dispose();Check(!GameState.inCursorMenu&&Refs.charController.enabled,"dispose returns owned input state");}
        Console.WriteLine(checks+" device association and collection menu lifecycle checks passed with production rules and native API doubles. Physical placement and UI remain live checks.");
    }
}
