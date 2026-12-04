namespace Netak.Core.Services;

public class QuotaSnapshot
{
    public long TotalQuotaBytes { get; init; }
    public long DeviceConsumedBytes { get; init; }
    public long ExternalConsumedBytes { get; init; }
    public long TotalConsumedBytes => DeviceConsumedBytes + ExternalConsumedBytes;
    public long
 RemainingBytes => Math.Max(0, TotalQuotaBytes - TotalConsumedBytes);

    pub

lic double TotalGb => BytesToGb(TotalQuotaBytes);
    public do
uble ConsumedGb => BytesToGb(TotalConsumedBytes);
    public do
uble RemainingGb => BytesToGb(RemainingBytes);


    public doub
le ConsumedPercentage => TotalQuotaBytes <= 0
 
       ? 0
    
    : Math.Min(100.0, (double)TotalConsumedBytes / TotalQuotaBytes * 100.0);



    public double RemainingPercentage => Math.Max(0.0, 100.0 - ConsumedPercentage);
    public 
bool IsQuotaDepleted => RemainingBytes <= 0 && TotalQuotaBytes > 0;

    pub

lic static double BytesToGb(long bytes) => bytes / (1024.0 * 1024.0 * 1024.0);

    public static double BytesToMb(long bytes) => bytes / (1024.0 * 1024.0);
  
  public static long GbToBytes(double gb) => (long)Math.Round(gb * 1024.0 * 1024.0 * 1024.0);
}


public cla

ss QuotaTrackerEngine
{
   

 private long _totalQuotaBytes;
    private lo
ng _deviceConsumedBytes;
    
private long _externalConsumedBytes;

    

public QuotaTrackerEngine(long totalQuotaBytes, long deviceConsumedBytes = 0, long externalConsumedBytes = 0)
 
   {
        
_totalQuotaBytes = Math.Max(0, totalQuotaBytes);
        _dev
iceConsumedBytes = Math.Max(0, deviceConsumedBytes);
       
 _externalConsumedBytes = Math.Max(0, externalConsumedBytes);
 
   }

  

  public QuotaSnapshot RecordTrafficDelta(long deltaBytes)
 
   {
      
  if (deltaBytes > 0)
      
  {
        
    _deviceConsumedBytes += deltaBytes;
   
     }
     
   return GetSnapshot();
  
  }

 

   public QuotaSnapshot CalibrateRemainingGb(double actualRemainingGb)
    
{
        l
ong actualRemainingBytes = Math.Clamp(
    
        QuotaSnapshot.GbToBytes(actualRemainingGb),
      
      0,
  
          _totalQuotaBytes);


        lo
ng actualTotalConsumed = _totalQuotaBytes - actualRemainingBytes;
        
_externalConsumedBytes = Math.Max(0, actualTotalConsumed - _deviceConsumedBytes);

 

       if (actualTotalConsumed < _deviceConsumedBytes)
  
      {
 
           _deviceConsumedBytes = actualTotalConsumed;
 
           _externalConsumedBytes = 0;
 
       }


        
return GetSnapshot();
  
  }

 

   public QuotaSnapshot ResetWithNewQuotaGb(double newTotalQuotaGb)
  
  {
   
     _totalQuotaBytes = Math.Max(0, QuotaSnapshot.GbToBytes(newTotalQuotaGb));

        _deviceConsumedBytes = 0;
     
   _externalConsumedBytes = 0;

        return GetSnapshot();
 
   }


    pu
blic QuotaSnapshot GetSnapshot() => new()
 
   {
 
       TotalQuotaBytes = _totalQuotaBytes,
 
       DeviceConsumedBytes = _deviceConsumedBytes,
 
       ExternalConsumedBytes = _externalConsumedBytes
 
   };
}
