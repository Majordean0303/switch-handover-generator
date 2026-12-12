using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
namespace SwitchHandover.Desktop;

/// <summary>State of the status line: drives the colour of the status dot.</summary>
public enum StatusKind { Ready, Busy, Ok, Warning, Error }

public partial class UiOperation : ObservableObject {
 [ObservableProperty] private bool isBusy;
 [ObservableProperty] private string status="Ready";
 [ObservableProperty] private StatusKind statusKind=StatusKind.Ready;
 private CancellationTokenSource? _cancellation;
 public async Task RunAsync(Func<CancellationToken,Task> work) {
  if(IsBusy) return;
  using var cancellation=new CancellationTokenSource(); _cancellation=cancellation; IsBusy=true; StatusKind=StatusKind.Busy;
  try { await work(cancellation.Token); if(StatusKind==StatusKind.Busy) StatusKind=StatusKind.Ok; }
  catch(OperationCanceledException) { Status="Canceled"; StatusKind=StatusKind.Warning; }
  catch(Exception ex) { Status=ex.Message.Split('\n')[0].Trim(); StatusKind=StatusKind.Error; OnOperationError(ex); }
  finally { _cancellation=null; IsBusy=false; }
 }
 protected virtual void OnOperationError(Exception ex) { }
 [RelayCommand] private void Cancel()
 {
  if (_cancellation is { IsCancellationRequested: false } cts)
  {
   Status = "Canceling...";
   cts.Cancel();
  }
 }
}
