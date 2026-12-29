using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

sealed partial class Run {
    // At most 64 contiguous full blocks. Compare only with the same load condition.
    // Copy and sort the subset only for a potentially slow request.
    const int Window=64,MinPeers=16;
    const long ClusterSpan=8L*1048576;
    readonly double[] recentMs=new double[Window],peers=new double[Window];
    readonly bool[] recentShared=new bool[Window];
    int nextRecent,recentCount,sharedCount;
    long nextPosition,previous=-1,penultimate=-1;
    long localCompared,localCount,localBelow150,clusterCount;
    volatile bool localConfirmed,sharedVerified;
    sealed class Cluster {
        public long Start,End;
    }
    readonly Cluster[] clusters=new Cluster[8];
    Cluster activeCluster;

    double LocalTiming(long pos,int length,double ms,bool jump,bool shared){
        if(jump||pos!=nextPosition||length!=Plan.Unit){
            recentCount=nextRecent=sharedCount=0;
            previous=penultimate=-1;
            activeCluster=null;
        }
        nextPosition=pos+length;
        if(jump||length!=Plan.Unit)return 0;
        double limit=0;
        bool comparable=(shared?sharedCount:recentCount-sharedCount)>=MinPeers;
        if(comparable)localCompared++;
        if(ms>=50&&comparable){
            int n=0;
            for(int i=0;i<recentCount;i++)if(recentShared[i]==shared)peers[n++]=recentMs[i];
            Array.Sort(peers,0,n);
            double median=peers[(n-1)/2]; // Same nearest-rank definition as P50.
            double local=Math.Max(50,4*median);
            if(ms>=local){
                limit=local;
                localCount++;
                if(ms<150)localBelow150++;
                // Three separate anomalies must fit in one 8 MiB interval.
                // Merge consecutive qualifying triples, retaining only the first eight ranges.
                if(penultimate>=0&&nextPosition-penultimate<=ClusterSpan){
                    if(activeCluster==null){
                        activeCluster=new Cluster{Start=penultimate};
                        if(clusterCount<clusters.Length)clusters[clusterCount]=activeCluster;
                        clusterCount++;
                    }
                    activeCluster.End=nextPosition-1;
                }else activeCluster=null;
                penultimate=previous;previous=pos;
            }
        }
        if(recentCount==Window&&recentShared[nextRecent])sharedCount--;
        if(shared)sharedCount++;
        recentMs[nextRecent]=ms;
        recentShared[nextRecent]=shared;
        nextRecent=(nextRecent+1)%Window;
        if(recentCount<Window)recentCount++;
        return limit;
    }

    static double Priority(double ms,double localLimit){
        // Non-overlapping ranges preserve descending latency within each group.
        return ms>=150?2*ms:localLimit>0?150+ms:ms;
    }
    double RetryThreshold(){return Math.Min(150,Math.Max(50,4*Linear.P(50)));}
    double RepeatLimit(Sample s){return s.LocalLimit>0?Math.Min(threshold,s.LocalLimit):threshold;}
    public IEnumerable<long> SuspectOffsets(){
        lock(this){
            if(Errors!=0||RecheckErrors!=0)return new long[0];
            double limit=RetryThreshold();
            return candidates.Where(s=>!s.Jump&&s.Code==0&&(s.First>=limit||s.LocalLimit>0))
                .Select(s=>s.Offset).Distinct().Take(16).ToArray();
        }
    }
    void VerifySharedDelays(){
        if(Dock==null||Confirmed!=0||RetryCount!=RetryGoal||RetryGoal==0)return;
        // A capped shortlist, skipped repeats, or a single unverified address must not
        // mask a severe delay. Count every significant request from the whole pass.
        long significant=Linear.Slow+localBelow150;
        if(significant==0||Shared.Slow==0&&clusterCount==0)return;
        sharedVerified=candidates.Count(s=>!s.Jump&&s.Shared&&(s.First>=150||s.LocalLimit>0)
            &&s.Again[0]>0&&s.Again[0]<RepeatLimit(s)&&s.Again[1]>0&&s.Again[1]<RepeatLimit(s))==significant;
    }
    public bool SharedOnlyDelay{get{
        return Complete&&sharedVerified&&!Cancelled&&Fatal==null&&Errors==0&&RecheckErrors==0
            &&Confirmed==0&&Processed==Plan.Count&&Done==Plan.Bytes;
    }}
    public bool LocalConcern{get{return localConfirmed||clusterCount>0&&!SharedOnlyDelay;}}
    public string LatencySummary{get{
        string info=SharedOnlyDelay?"Только при совместном чтении":
            Confirmed>0?"Подтверждено при повторе · "+Confirmed:
            clusterCount>0?"Скоплений · "+clusterCount:
            Linear.Slow>0?"Подряд от 150 мс · "+Linear.Slow:
            localCount>0?"Локальных отклонений · "+localCount:
            Linear.Requests==Linear.Errors?"Нет последовательных замеров":"Подряд менее 150 мс";
        return Hist.Sum()==0?info:info+"    /    P99,9 всех успешных · "+P999+" мс";
    }}
    string LatencyDetails(){
        lock(this){
            var b=new StringBuilder();
            b.AppendLine(localCompared==0?"Для локального сравнения недостаточно последовательных замеров.":
                "Локальные отклонения    "+localCount+" из "+localCompared+" сопоставимых блоков    /    скопления    "+clusterCount);
            b.AppendLine("Для сравнения нужны хотя бы 16 из 64 предыдущих полных блоков подряд с такой же нагрузкой. Отклонение — время от 50 мс, как минимум вчетверо больше медианы.");
            if(clusterCount>0)b.AppendLine("Скопление — три отклонения в пределах 8 МиБ. Соседние тройки объединены. Показано до восьми диапазонов в порядке чтения.");
            foreach(var c in clusters)if(c!=null)b.AppendLine("Скопление    LBA "+(c.Start/Disk.Sector)+"–"+(c.End/Disk.Sector));
            if(SharedOnlyDelay)b.AppendLine("Все значимые задержки были при совместном чтении. Оба изолированных повтора каждого такого блока быстрее порога. Причина задержек не установлена.");
            return b.ToString().TrimEnd();
        }
    }
}
