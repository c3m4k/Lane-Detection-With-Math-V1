#pragma once
// Local linear fit in metres, anchored to the temporally validated centre.
double fitLane(const cv::Mat& mask,int row,double anchor) {
    double z0=row_to_distance(row), x0=px_to_lateral_m(anchor,row);
    double n=2, sz=0, sx=2*x0, szz=0, szx=0;
    for(double dz : {-2.,-1.,1.,2.}) {
        int y=distance_to_row(std::clamp(z0+dz,2.,9.));
        double z=row_to_distance(y)-z0;
        if(std::abs(z-dz)>0.2) continue;
        std::vector<int> lines,centres;
        detect_lane_lines_and_centers(mask,mask.rows,mask.cols,y,lines,centres);
        double best=1.2, x=0;
        for(int px:centres){
            double v=px_to_lateral_m(px,y);
            if(std::abs(v-x0)<best){ x=v;best=std::abs(v-x0); }
        }
        if(best>=1.2) continue;
        n++; sz+=z; sx+=x; szz+=z*z; szx+=z*x;
    }
    double det=n*szz-sz*sz;
    if(n<4 || det<1e-5) return anchor;
    double dx=std::clamp((sx*szz-sz*szx)/det-x0,-0.3,0.3);
    return anchor+dx*(row-HORIZON_Y_PX)/CAM_HEIGHT_M;
}

// Independent check for two continuous painted edges on a near-straight road.
// Require width, paint thickness and alignment consistency in ground coordinates.
std::optional<double> paintedCenter(const cv::Mat& bgr){
    double sum=0,prevWidth=0,prevX=0;
    for(double z : {4.,5.,6.,7.,8.}){
        int row=distance_to_row(z);
        double scale=CAM_HEIGHT_M/(row-HORIZON_Y_PX);
        const auto* line=bgr.ptr<cv::Vec3b>(row);
        auto bright=[&](int i){auto p=line[i];return std::min({p[0],p[1],p[2]})>188;};
        if(bright(WIDTH/2))return {};
        auto edge=[&](int sign){
            int i=WIDTH/2;
            while(i>0 && i<WIDTH-1 && !bright(i))i+=sign;
            int start=i;
            while(i>0 && i<WIDTH-1 && bright(i))i+=sign;
            double thickness=std::abs(i-start)*scale;
            if(thickness<0.055 || thickness>0.27)return 0.;
            return (0.5*(i+start)-WIDTH/2)*scale;
        };
        double l=edge(-1),r=edge(1),width=r-l,x=(l+r)*0.5;
        if(l>=0 || r<=0 || width<2.6 || width>4.3 || std::abs(x)>0.65)return {};
        if(prevWidth && (std::abs(width-prevWidth)>0.24 || std::abs(x-prevX)>0.12))return {};
        prevWidth=width;prevX=x;sum+=x;
    }
    return sum/5;
}
