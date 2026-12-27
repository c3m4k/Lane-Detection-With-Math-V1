#pragma once
// Mutex shared with Unity. Inference always runs on a private snapshot.
struct ControlBus {
    HANDLE gate = OpenMutexA(SYNCHRONIZE | MUTEX_MODIFY_STATE, FALSE, "SelfDriveGate_V2");
    unsigned char *pixels, *data;
    float* gps;
    unsigned frame=0, epoch=0;
    bool newRoute=false;
    ControlBus(void* image,void* control,void* route):
        pixels((unsigned char*)image),data((unsigned char*)control),gps((float*)route) {
        if (!gate) throw std::runtime_error("Unity V2 gate unavailable");
    }
    ~ControlBus(){ CloseHandle(gate); }
    struct Lock {
        HANDLE h;
        Lock(HANDLE m):h(m){
            auto rc=WaitForSingleObject(h,500);
            if(rc==WAIT_ABANDONED) ReleaseMutex(h);
            if(rc!=WAIT_OBJECT_0) throw std::runtime_error("V2 sync error");
        }
        ~Lock(){ReleaseMutex(h);}
    };
    unsigned get(int offset){ unsigned n; memcpy(&n,data+offset,4);return n; }
    bool read(void* dst,float* state,float* route){
        Lock lock(gate);
        unsigned id=get(24), generation=get(32);
        if (!id || get(36)!=2 || (!generation) || (frame==id && generation==epoch)) return false;
        newRoute=generation!=epoch;
        if(newRoute){
            memcpy(route,gps,GPS_SIZE);
            if(route[0]!=1 || !(route[1]>=1 && route[1]<=1000 && floor(route[1])==route[1]))
                route[1]=0;
            for(int i=2;i<2+4*route[1];++i)
                if(!std::isfinite(route[i])) route[1]=0;
        }
        frame=id; epoch=generation;
        memcpy(state,data,24);
        memcpy(dst,pixels+(id&1)*FRAME_SIZE,FRAME_SIZE);
        return true;
    }
    void send(float steering,float speed){
        Lock lock(gate);
        if(epoch!=get(32)) return;
        if(!std::isfinite(steering)||!std::isfinite(speed)) speed=steering=0;
        memcpy(data,&steering,4);
        memcpy(data+4,&speed,4);
        memcpy(data+28,&frame,4);
    }
};
