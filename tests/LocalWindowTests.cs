// Offline only. Methods extracted from fix4. Menus and the selected unit are simulated.
using System;
using System.Collections.Generic;
using System.Linq;
public static class LocalWindowTests {
 internal enum ServiceWindowsType { None,Equipment,Inventory,SmartItem,CharacterInfo,Mythic,Spellbook,Journal,Encyclopedia,LocalMap }
 internal enum FullScreenUIType { CharacterScreen,SpellBook }
 const ServiceWindowsType Mech=(ServiceWindowsType)51,Visual=(ServiceWindowsType)50;
 internal class ServiceWindowsVM {
    internal ServiceWindowsType CurrentWindow;
    internal void HandleOpenWindowOfType(ServiceWindowsType type) {
       HideWindowPostfix(CurrentWindow);
       CurrentWindow=type;
       ShowWindowPostfix(this,type);
    }
    internal void HandleCloseAll(){HandleOpenWindowOfType(ServiceWindowsType.None);}
 }
 internal class Page {
    public bool visible,selected;
    public int draws;
    public void SelectWorkbenchTab(){selected=true;}
    public void Refresh(){draws++;}
    public void ShowAndRefresh(){visible=true;Refresh();}
    public void HidePage(){visible=false;}
 }
 static class SpheresUI {
    internal static ServiceWindowsVM ActiveServiceWindowsVM;
    internal static Page ActivePageView;
internal const ServiceWindowsType SpheresWindowType = (ServiceWindowsType)52;

        // The native selector binds by index. LocalMap is omitted on the global map
        // and VA2 expects the final entry, so anchor both lists to Spellbook.
        internal static int MenuInsertIndex(int spellbook, int visual, int count)
            => spellbook >= 0 ? spellbook + 1 : visual >= 0 ? visual : count;

        internal static void Open()
        {
            var vm = ActiveServiceWindowsVM;
            if (vm == null) return;
            ActivePageView?.SelectWorkbenchTab();
            if (vm.CurrentWindow != SpheresWindowType)
                vm.HandleOpenWindowOfType(SpheresWindowType);
            else
                ActivePageView?.Refresh();
        }

        internal static void Toggle()
        {
            var vm = ActiveServiceWindowsVM;
            if (vm == null) return;
            if (vm.CurrentWindow == SpheresWindowType)
                vm.HandleCloseAll();
            else
                vm.HandleOpenWindowOfType(SpheresWindowType);
        }

 }
private static void Postfix(ServiceWindowsType type, ref string __result)
        {
            if (type == SpheresUI.SpheresWindowType)
                __result = "魔域";
        }
private static void ShowWindowPostfix(ServiceWindowsVM __instance, ServiceWindowsType type)
        {
            SpheresUI.ActiveServiceWindowsVM = __instance;
            if (type == SpheresUI.SpheresWindowType)
                SpheresUI.ActivePageView?.ShowAndRefresh();
        }
private static void HideWindowPostfix(ServiceWindowsType type)
        {
            if (type == SpheresUI.SpheresWindowType)
                SpheresUI.ActivePageView?.HidePage();
        }
private static void GetFullScreenUITypePostfix(ServiceWindowsType type, ref FullScreenUIType __result)
        {
            if (type == SpheresUI.SpheresWindowType)
                __result = FullScreenUIType.SpellBook;
        }

 static int count;
 static void Check(bool b){if(!b)throw new Exception("Window check failed at "+count);count++;}
 static void Insert(List<ServiceWindowsType> order,ServiceWindowsType item) {
    if(item==Visual)order.Add(Visual);
    if(item==Mech)order.Insert(order.IndexOf(ServiceWindowsType.Mythic)+1,Mech);
    if(item==SpheresUI.SpheresWindowType)
       order.Insert(SpheresUI.MenuInsertIndex(order.IndexOf(ServiceWindowsType.Spellbook),order.IndexOf(Visual),order.Count),item);
 }
 static List<ServiceWindowsType> Make(bool global,bool view,int[] order) {
    var items=Enum.GetValues(typeof(ServiceWindowsType)).Cast<ServiceWindowsType>().Skip(1)
      .Where(x=>!global||x!=ServiceWindowsType.LocalMap)
      .Where(x=>!view||x!=ServiceWindowsType.Equipment&&x!=ServiceWindowsType.SmartItem).ToList();
    foreach(int n in order)Insert(items,(ServiceWindowsType)n);
    if(!view)items.RemoveAll(x=>x==ServiceWindowsType.Equipment||x==ServiceWindowsType.SmartItem);
    return items;
 }
 public static int Run(){
    count=0;
    var id=SpheresUI.SpheresWindowType;
    Check((int)id==52 && !Enum.IsDefined(typeof(ServiceWindowsType),id));
    foreach(bool global in new[]{false,true})
    foreach(var order in new[]{new[]{52},new[]{51,52},new[]{52,51},new[]{50,52},new[]{52,50},
        new[]{50,51,52},new[]{50,52,51},new[]{51,50,52},new[]{51,52,50},new[]{52,50,51},new[]{52,51,50}}) {
       var list=Make(global,false,order);
       var buttons=Make(global,true,order.Reverse().ToArray());
       Check(list.SequenceEqual(buttons)&&list.Distinct().Count()==list.Count);
       Check(list.IndexOf(id)==list.IndexOf(ServiceWindowsType.Spellbook)+1);
       Check(!list.Contains(Mech)||list.IndexOf(Mech)==list.IndexOf(ServiceWindowsType.Mythic)+1);
       Check(!list.Contains(Visual)||list.Last()==Visual);
    }
    Check(SpheresUI.MenuInsertIndex(-1,3,4)==3 && SpheresUI.MenuInsertIndex(-1,-1,3)==3);
    var vm=SpheresUI.ActiveServiceWindowsVM=new ServiceWindowsVM();
    var page=SpheresUI.ActivePageView=new Page();
    foreach(var foreign in new[]{Mech,Visual,ServiceWindowsType.Spellbook,ServiceWindowsType.None}){
       string name="original";Postfix(foreign,ref name);Check(name=="original");
       FullScreenUIType mode=FullScreenUIType.CharacterScreen;GetFullScreenUITypePostfix(foreign,ref mode);
       Check(mode==FullScreenUIType.CharacterScreen);
       vm.HandleOpenWindowOfType(foreign);Check(!page.visible);
       SpheresUI.Toggle();Check(vm.CurrentWindow==id&&page.visible);
       SpheresUI.Toggle();Check(vm.CurrentWindow==ServiceWindowsType.None&&!page.visible);
       vm.HandleOpenWindowOfType(foreign);page.selected=false;
       SpheresUI.Open();Check(page.selected&&page.visible&&vm.CurrentWindow==id);
       int before=page.draws;SpheresUI.Open();Check(page.visible&&page.draws==before+1);
       vm.HandleOpenWindowOfType(foreign);Check(!page.visible);
    }
    string title="";Postfix(id,ref title);Check(title=="魔域");
    FullScreenUIType active=FullScreenUIType.CharacterScreen;GetFullScreenUITypePostfix(id,ref active);
    Check(active==FullScreenUIType.SpellBook);
    return count;
 }
}
