#pragma once
// Arc-length reference. All distances in metres, limits returned in km/h.
class RouteGuide {
    using P=cv::Point2d;
    struct Sample { P pos; double s,cap; bool junction; };
    std::vector<Sample> path;
    size_t cursor=0;
    void add(P p,double speed,bool j){
        double ds=path.empty()?0:cv::norm(p-path.back().pos);
        if(!path.empty() && ds<1e-5) return;
        path.push_back({p,path.empty()?0:path.back().s+ds,speed,j});
    }
public:
    struct Reference { Point2D goal; double s,limit; bool junction,arrived; };
    void reset(const std::vector<std::array<float,4>>& w){
        path.clear(); cursor=0;
        if(w.empty()) return;
        auto p=[&](size_t i){return P(w[i][0],w[i][1]);};
        // Optional lower ceiling for repeatable validation runs.
        double ceiling=MAX_SPEED_KMH;
        char setting[16]{};
        DWORD size=GetEnvironmentVariableA("V2_SPEED_CAP",setting,sizeof(setting));
        if(size && size<sizeof(setting)){
            int value=std::atoi(setting);
            if(value>=30 && value<=60) ceiling=value;
        }
        add(p(0),ceiling,false);
        for(size_t i=0;i+1<w.size();++i){
            P a=p(i),b=p(i+1);
            double len=cv::norm(b-a);
            bool j=w[i][3]>0.5;
            // Cubic tangent to both road segments, independent of entry yaw.
            P u=b-a,v=u;
            if(j && i && i+2<w.size()){ u=a-p(i-1); v=p(i+2)-b; }
            u*=1/std::max(0.001,cv::norm(u)); v*=1/std::max(0.001,cv::norm(v));
            double arm=len*(j?0.39:1./3.);
            int n=std::max(1,(int)ceil(len/0.35));
            for(int k=1;k<=n;++k){
                double t=double(k)/n,r=1-t;
                P pt=a*(r*r*r)+(a+u*arm)*(3*r*r*t)+(b-v*arm)*(3*r*t*t)+b*(t*t*t);
                double cap=j?JUNCTION_SPEED_CAP_KMH:ceiling;
                // Bound lateral acceleration from heading change per metre.
                for(size_t m=i;m<=i+1;++m){
                    if(!m || m+1>=w.size() || w[m][3] || w[m-1][3]) continue;
                    double span=0.5*(cv::norm(p(m)-p(m-1))+cv::norm(p(m+1)-p(m)));
                    double k=std::abs(w[m][2])*PI/180./std::max(0.5,span);
                    if(k>0.001) cap=std::min(cap,3.6*std::sqrt(2.35/k));
                }
                add(pt,cap,j);
            }
        }
        path.back().cap=0;
        // Backward braking envelope including actuator lag.
        for(size_t i=path.size()-1;i>0;--i){
            auto &prev=path[i-1]; auto &cur=path[i];
            prev.cap=std::min(prev.cap,sqrt(cur.cap*cur.cap+2*1.65*12.96*(cur.s-prev.s)));
        }
    }
    P at(double s) const{
        auto it=std::lower_bound(path.begin(),path.end(),s,[](const Sample& a,double x){return a.s<x;});
        if(it==path.end())return path.back().pos;
        if(it==path.begin())return it->pos;
        auto &a=*(it-1);
        return a.pos+(it->pos-a.pos)*((s-a.s)/(it->s-a.s));
    }
    Reference track(const VehicleState& car){
        P pos(car.x,car.y);
        double best=1e9;
        size_t first=cursor;
        for(size_t k=first;k<path.size() && path[k].s-path[first].s<12;++k){
            double e=cv::norm(path[k].pos-pos);
            if(e<best){cursor=k;best=e;}
        }
        auto &q=path[cursor];
        bool j=q.junction;
        for(size_t k=cursor;k<path.size() && path[k].s-q.s<3;++k) j|=path[k].junction;
        double ahead=j?2.05:std::clamp(2.6+car.speed_ms*0.405,3.2,9.0);
        auto g=at(q.s+ahead);
        double left=path.back().s-q.s;
        // Preview braking by the response time of the speed loop.
        double cap=q.cap;
        for(size_t i=cursor;i<path.size() && path[i].s-q.s<=0.60*car.speed_ms;++i)
            cap=std::min(cap,path[i].cap);
        if(best>0.65 && !j) cap=std::min(cap,22.);
        cap=std::max(4.,cap);
        if(best>3.5) cap=0;
        return {{g.x,g.y},q.s,cap,j,left<2.5 && cv::norm(pos-path.back().pos)<DESTINATION_RADIUS};
    }
};
