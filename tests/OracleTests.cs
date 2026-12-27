using System;
using System.Collections.Generic;
using System.Linq;
public static class OracleCheck {
enum FeatureGroup{Other,OracleMystery}
class FeatureSelectionState {public Sel Selection;public Item SelectedItem;}
class Sel {public FeatureGroup GetGroup()=>FeatureGroup.OracleMystery;}
class Item {public BlueprintFeature Feature;}
class UnitDescriptor {public HashSet<BlueprintFeature> Facts=new HashSet<BlueprintFeature>(); public bool HasFact(BlueprintFeature f)=>Facts.Contains(f);}
class LevelUpState {public List<FeatureSelectionState> Selections=new List<FeatureSelectionState>();}
class BlueprintFeature {}
static class Incanter {public static Sel MysterySpecSelection=new Sel();}
class Requirement {
public BlueprintFeature[] Original,Adapted; public int Amount=1; public bool Invert=false;
internal bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state)
        {
            if (unit == null) return false;
            bool Has(BlueprintFeature f) => f != null && (unit.HasFact(f) ||
                (state?.Selections?.Any(s => s?.SelectedItem?.Feature == f &&
                 (s.Selection == Incanter.MysterySpecSelection || s.Selection?.GetGroup() == FeatureGroup.OracleMystery)) ?? false));
            int count = 0;
            for (int i = 0; i < Original.Length; ++i)
                if (Has(Original[i]) || Has(Adapted[i])) ++count;
            return (count >= Amount) != Invert;
        }
        }
public static int Run(){
int tests=0;
var originals=Enumerable.Range(0,9).Select(i=>new BlueprintFeature()).ToArray();
var clones=Enumerable.Range(0,9).Select(i=>new BlueprintFeature()).ToArray();
var rows=new int[][]{new int[]{6},new int[]{8},new int[]{2},new int[]{1},new int[]{1},new int[]{7},new int[]{0},new int[]{3},new int[]{4},new int[]{3},new int[]{6},new int[]{1,4},new int[]{2},new int[]{4},new int[]{5},new int[]{3},new int[]{3},new int[]{7},new int[]{7},new int[]{5},new int[]{3},new int[]{7},new int[]{7},new int[]{8},new int[]{1},new int[]{5},new int[]{4},new int[]{4},new int[]{8},new int[]{6},new int[]{3},new int[]{5},new int[]{2},new int[]{0},new int[]{7},new int[]{2},new int[]{0},new int[]{4},new int[]{6},new int[]{1},new int[]{2},new int[]{8},new int[]{4},new int[]{5},new int[]{0},new int[]{0},new int[]{2},new int[]{6},new int[]{0},new int[]{8},new int[]{6},new int[]{8},new int[]{3},new int[]{8},new int[]{1},new int[]{7},new int[]{3},new int[]{1},new int[]{5},new int[]{1}};
foreach(var ids in rows){
var req=new Requirement{Original=ids.Select(i=>originals[i]).ToArray(),Adapted=ids.Select(i=>clones[i]).ToArray()};
for(int i=0;i<9;++i)
foreach(int mode in new[]{0,1,2,3}){
var unit=new UnitDescriptor();var state=new LevelUpState();
if(mode==0)unit.Facts.Add(originals[i]);
if(mode==1)unit.Facts.Add(clones[i]);
if(mode==2)state.Selections.Add(new FeatureSelectionState{Selection=Incanter.MysterySpecSelection,SelectedItem=new Item{Feature=clones[i]}});
bool expected=mode!=3 && ids.Contains(i);
if(req.CheckInternal(null,unit,state)!=expected)throw new Exception("oracle mismatch");
tests++;
}}
return tests;
}}