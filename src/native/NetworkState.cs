using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Networking.Connectivity;

namespace Prism {
 internal readonly struct NetworkState {
  internal readonly string Icon,Description;
  NetworkState(string icon,string desc){Icon=icon;Description=desc;}
  internal static NetworkState Resolve(uint type,bool wifi,bool cellular,byte? bars,bool local=false){
   string suffix=local?" · 无互联网访问":"";
   if(wifi||type==71){
    string icon=!bars.HasValue||bars>=4?"wifi":bars>=2?"wifi-mid":"wifi-low";
    return new NetworkState(icon,"Wi-Fi"+(bars.HasValue?" · 信号 "+Math.Min(5,(int)bars.Value)+"/5":"")+suffix);
   }
   if(type==6)return new NetworkState("ethernet","以太网"+suffix);
   if(cellular)return new NetworkState("mobile","移动网络"+suffix);
   return new NetworkState("globe",type==0?"未连接到网络":"网络连接"+suffix);
  }
  internal static NetworkState Read(){
   try{
    var p=NetworkInformation.GetInternetConnectionProfile();
    if(p==null)p=NetworkInformation.GetConnectionProfiles()
      .Where(x=>x.GetNetworkConnectivityLevel()!=NetworkConnectivityLevel.None)
      .OrderByDescending(x=>x.GetNetworkConnectivityLevel()==NetworkConnectivityLevel.InternetAccess)
      .FirstOrDefault(x=>x.IsWlanConnectionProfile||x.IsWwanConnectionProfile||x.NetworkAdapter?.IanaInterfaceType==6);
    if(p==null||p.GetNetworkConnectivityLevel()==NetworkConnectivityLevel.None)return Resolve(0,false,false,null);
    byte? bars=null;
    if(p.IsWlanConnectionProfile)try{bars=p.GetSignalBars();}catch(Exception){}
    return Resolve(p.NetworkAdapter?.IanaInterfaceType??1,p.IsWlanConnectionProfile,p.IsWwanConnectionProfile,bars,
       p.GetNetworkConnectivityLevel()!=NetworkConnectivityLevel.InternetAccess);
   }catch(Exception){return new NetworkState("globe","网络状态暂不可用");}
  }
 }
 internal sealed class NetworkMonitor:IDisposable {
  readonly Shelf shelf;
  int dirty=1;
  long next;
  bool reading,subscribed,disposed;
  public NetworkMonitor(Shelf dock){
   shelf=dock;
   try{NetworkInformation.NetworkStatusChanged+=Changed;subscribed=true;}catch(Exception){}
  }
  void Changed(object sender)=>Interlocked.Exchange(ref dirty,1);
  public async void Refresh(long now){
   if(disposed||reading||!Theme.DockStatus)return;
   if(Interlocked.Exchange(ref dirty,0)==0&&now<next)return;
   reading=true;next=now+5500;
   try{
    var value=await Task.Run(()=>NetworkState.Read());
    if(!disposed)shelf.SetNetwork(value);
   }finally{reading=false;}
  }
  public void Dispose(){
   disposed=true;
   if(subscribed)try{NetworkInformation.NetworkStatusChanged-=Changed;}catch(Exception){}
   subscribed=false;
  }
 }
}