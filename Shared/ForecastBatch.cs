namespace Portfolio;

public static class ForecastBatch
{
    const int Capacity=3;
    // Manual and scheduled forecasts can overlap in the Windows desktop process.
    static readonly SemaphoreSlim slots=new(Capacity,Capacity);

    public static async Task Run<T>(IReadOnlyList<T> assets,
        Func<T,CancellationToken,Task<bool>> analyze,CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        int next=-1;

        async Task Worker()
        {
            try{
                while(!stop.IsCancellationRequested){
                    int index=Interlocked.Increment(ref next);
                    if(index>=assets.Count)return;
                    await slots.WaitAsync(stop.Token);
                    try{
                        stop.Token.ThrowIfCancellationRequested();
                        if(!await analyze(assets[index],stop.Token)){stop.Cancel();return;}
                    }finally{slots.Release();}
                }
            }catch(OperationCanceledException) when(stop.IsCancellationRequested){}
            catch{stop.Cancel();throw;}
        }

        await Task.WhenAll(Enumerable.Range(0,Math.Min(Capacity,assets.Count)).Select(_=>Worker()));
        cancellation.ThrowIfCancellationRequested();
    }
}
