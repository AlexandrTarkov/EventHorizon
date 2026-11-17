using System;
using System.Collections.Generic;

namespace EventHorizon.Input
{
    public readonly struct NavPoint {
        public readonly float X,Y;
        public NavPoint(float x,float y) { X=x;Y=y; }
    }
    public readonly struct StairConnection {
        public readonly int Id; public readonly NavPoint Bottom,Top;
        public StairConnection(int id,NavPoint bottom,NavPoint top) { Id=id;Bottom=bottom;Top=top; }
    }
    public readonly struct RouteStep {
        public readonly NavPoint Target; public readonly int StairId;
        public RouteStep(NavPoint target,int stairId) { Target=target;StairId=stairId; }
    }
    public static class MouseRoutePlanner
    {
        struct Edge { public int To,StairId;public float Cost; }
        static bool Finite(NavPoint p) => !float.IsNaN(p.X)&&!float.IsNaN(p.Y)&&!float.IsInfinity(p.X)&&!float.IsInfinity(p.Y);
        static float Distance(NavPoint a,NavPoint b) => (float)Math.Sqrt((double)(a.X-b.X)*(a.X-b.X)+(double)(a.Y-b.Y)*(a.Y-b.Y));
        static bool OnSegment(NavPoint p,StairConnection s) {
            double x=s.Top.X-s.Bottom.X,y=s.Top.Y-s.Bottom.Y,length=x*x+y*y;
            if(length<.000001) return false;
            double t=((p.X-s.Bottom.X)*x+(p.Y-s.Bottom.Y)*y)/length;
            if(t<0 || t>1) return false;
            double dx=p.X-s.Bottom.X-t*x,dy=p.Y-s.Bottom.Y-t*y;
            return dx*dx+dy*dy<=.32*.32;
        }
        public static List<RouteStep> Plan(NavPoint start,NavPoint goal,IReadOnlyList<StairConnection> stairs,Func<NavPoint,NavPoint,bool> canWalk)
        {
            if(stairs==null) throw new ArgumentNullException(nameof(stairs));
            if(canWalk==null) throw new ArgumentNullException(nameof(canWalk));
            if(!Finite(start)||!Finite(goal)) throw new ArgumentException("Invalid route coordinates");
            var ids=new HashSet<int>();
            foreach(var s in stairs) if(s.Id<0||!ids.Add(s.Id)||!Finite(s.Bottom)||!Finite(s.Top)) throw new ArgumentException("Invalid staircase");
            var result=new List<RouteStep>();
            if(Distance(start,goal)<.01f) return result;
            int n=2+stairs.Count*2;
            var points=new NavPoint[n];points[0]=start;points[1]=goal;
            var graph=new List<Edge>[n];
            for(int i=0;i<n;i++) graph[i]=new List<Edge>();
            for(int i=0;i<stairs.Count;i++) { points[2+i*2]=stairs[i].Bottom;points[3+i*2]=stairs[i].Top; }
            void Connect(int a,int b,int stairId,float weight=1f) {
                float cost=Distance(points[a],points[b])*weight;
                graph[a].Add(new Edge{To=b,Cost=cost,StairId=stairId});
                graph[b].Add(new Edge{To=a,Cost=cost,StairId=stairId});
            }
            for(int a=0;a<n;a++) for(int b=a+1;b<n;b++)
                if(Math.Abs(points[a].Y-points[b].Y)<.25f && canWalk(points[a],points[b])) Connect(a,b,-1);
            for(int i=0;i<stairs.Count;i++) {
                var s=stairs[i];int bottom=2+i*2,top=bottom+1;
                if(Distance(s.Bottom,s.Top)<.001f) continue;
                Connect(bottom,top,s.Id,1.25f);
                bool onStart=OnSegment(start,s),onGoal=OnSegment(goal,s);
                if(onStart) { Connect(0,bottom,s.Id,1.25f);Connect(0,top,s.Id,1.25f); }
                if(onGoal) { Connect(1,bottom,s.Id,1.25f);Connect(1,top,s.Id,1.25f); }
                if(onStart&&onGoal) Connect(0,1,s.Id,1.25f);
            }
            var distance=new float[n];var previous=new int[n];var previousStair=new int[n];var visited=new bool[n];
            for(int i=0;i<n;i++) { distance[i]=float.PositiveInfinity;previous[i]=-1;previousStair[i]=-1; }
            distance[0]=0;
            for(int loop=0;loop<n;loop++) {
                int node=-1;float best=float.PositiveInfinity;
                for(int i=0;i<n;i++) if(!visited[i]&&distance[i]<best) {node=i;best=distance[i];}
                if(node<0 || node==1) break;
                visited[node]=true;
                foreach(var edge in graph[node]) {
                    float cost=distance[node]+edge.Cost;
                    if(visited[edge.To]||cost>=distance[edge.To]) continue;
                    distance[edge.To]=cost;previous[edge.To]=node;previousStair[edge.To]=edge.StairId;
                }
            }
            if(previous[1]<0) return result;
            for(int node=1;node!=0;node=previous[node]) result.Add(new RouteStep(points[node],previousStair[node]));
            result.Reverse();return result;
        }
    }
}
