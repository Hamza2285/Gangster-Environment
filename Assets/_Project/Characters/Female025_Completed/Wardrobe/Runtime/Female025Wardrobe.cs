using UnityEngine;
using System;
using System.Collections.Generic;

namespace Gamebox.Characters {
 [ExecuteAlways, DisallowMultipleComponent]
 public sealed class Female025Wardrobe : MonoBehaviour {
  [Serializable] public class Item {
   public string category, displayName;
   public GameObject costume;
   public Texture2D bodyMask;
  }
  [SerializeField] public Renderer body;
  [SerializeField] public Item[] items = Array.Empty<Item>();
  [SerializeField] public bool enforceExclusiveSlots = true;
  static readonly int MaskId = Shader.PropertyToID("_WardrobeMask");
  static readonly Dictionary<Texture2D,byte[]> maskCache = new Dictionary<Texture2D,byte[]>();
  Texture2D combined; byte[] pixels; bool[] state; MaterialPropertyBlock block;
  public int ActiveMaskCount {get;private set;}
  string Slot(Item item) => item.category=="Tops"||item.category=="Jackets"?"UpperBody":item.category=="Accessories"?item.displayName:item.category;
  void OnEnable(){state=null;Refresh();}
  void OnValidate(){state=null;}
  void LateUpdate(){Refresh();}
  public void SetCostume(string name,bool enabled){
   foreach(var item in items) if(item!=null&&item.costume&&item.displayName==name){
    if(enabled&&enforceExclusiveSlots)foreach(var other in items)if(other!=null&&other!=item&&other.costume&&Slot(other)==Slot(item))other.costume.SetActive(false);
    item.costume.SetActive(enabled);break;
   }
   Refresh(true);
  }
  public void Refresh(bool force=false){
   if(!body||items==null||!isActiveAndEnabled)return;
   bool changed=force||state==null||state.Length!=items.Length;
   var old=state; if(changed)state=new bool[items.Length];
   // The latest manually enabled item wins within a clothing slot. This also works when toggling Hierarchy objects.
   if(enforceExclusiveSlots){
    for(int i=0;i<items.Length;i++){
     var it=items[i]; if(it==null||!it.costume||!it.costume.activeSelf)continue;
     if(old!=null&&i<old.Length&&old[i])continue;
     for(int j=0;j<items.Length;j++)if(j!=i&&items[j]!=null&&items[j].costume&&items[j].costume.activeSelf&&Slot(items[j])==Slot(it))items[j].costume.SetActive(false);
    }
   }
   for(int i=0;i<items.Length;i++){bool active=items[i]!=null&&items[i].costume&&items[i].costume.activeInHierarchy; if(state[i]!=active){state[i]=active;changed=true;}}
   if(!changed)return;
   ActiveMaskCount=0;Texture2D first=null;
   for(int i=0;i<items.Length;i++)if(state[i]&&items[i].bodyMask){first=items[i].bodyMask;break;}
   if(!first){ApplyMask(Texture2D.whiteTexture);return;}
   int size=first.width*first.height;
   if(combined==null||combined.width!=first.width||combined.height!=first.height){
    ReleaseMask();combined=new Texture2D(first.width,first.height,TextureFormat.R8,false,true){name="Female025 Runtime Combined Body Mask",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};pixels=new byte[size];
   }
   Array.Fill(pixels,(byte)255);
   for(int i=0;i<items.Length;i++){
    var m=items[i].bodyMask;if(!state[i]||!m||m.width*m.height!=size)continue;
    if(!maskCache.TryGetValue(m,out var src)){
     if(m.format==TextureFormat.R8)src=m.GetRawTextureData<byte>().ToArray();
     else {var colors=m.GetPixels32();src=new byte[colors.Length];for(int j=0;j<src.Length;j++)src[j]=colors[j].r;}
     maskCache[m]=src;
    }
    for(int j=0;j<size;j++)if(src[j]<pixels[j])pixels[j]=src[j];ActiveMaskCount++;
   }
   combined.SetPixelData(pixels,0);combined.Apply(false,false);ApplyMask(combined);
  }
  void ApplyMask(Texture texture){if(!body)return;if(block==null)block=new MaterialPropertyBlock();body.GetPropertyBlock(block);block.SetTexture(MaskId,texture);body.SetPropertyBlock(block);}
  void OnDisable(){ApplyMask(Texture2D.whiteTexture);state=null;ReleaseMask();}
  void OnDestroy(){ReleaseMask();}
  void ReleaseMask(){if(combined){if(Application.isPlaying)Destroy(combined);else DestroyImmediate(combined);}combined=null;pixels=null;}
 }
}

