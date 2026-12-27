#include <windows.h>

#include <iostream>
#include <fstream>
#include <filesystem>
#include <chrono>
#include <thread>
#include <array>
#include <limits>
#include <vector>
#include <string>
#include <cstring>
#include <cstdio>
#include <cmath>
#include <algorithm>
#include <optional>

#include <opencv2/opencv.hpp>
#include <opencv2/core/utils/logger.hpp>

#include <torch/script.h>
#include <torch/torch.h>
#include <torch/nn/functional.h>

using namespace std;
using namespace cv;
namespace fs = std::filesystem;

constexpr double PI = 3.14159265358979323846;

// ============================================================
// MODEL / DOSYA YOLLARI
// ============================================================
const string MODEL_PATH = (fs::path(__FILE__).parent_path() / "yolopv2.pt").string();

const int IMG_SIZE = 640;
const int STRIDE = 32;
const float CONF_THRES = 0.4f;
const float IOU_THRES = 0.45f;
static const std::vector<int64_t> DET_STRIDES = {8, 16, 32};

// ============================================================
// SHARED MEMORY
// ============================================================
const int WIDTH = 1280;
const int HEIGHT = 720;
const size_t FRAME_SIZE = (size_t)WIDTH * HEIGHT * 3;

const char* IMAGE_SHM_NAME = "SelfDriveImageRAM_V2";
const char* CONTROL_SHM_NAME = "SelfDriveControlRAM_V2";
const size_t CONTROL_SIZE = 40;
const char* GPS_SHM_NAME = "SelfDriveGPSRAM_V2";
const size_t GPS_SIZE = 16008;

// ctrl_ptr: [0]=direksiyon (-1..1, sag +), [1]=hedef hiz (km/h),
//           [2]=x (m), [3]=y (m), [4]=yaw (derece), [5]=hiz (m/s)

// ============================================================
// SERIT SECIM PARAMETRELERI
// ============================================================
const double MIN_LOOKAHEAD_RATIO = 0.57;   // goruntude satir alt/ust siniri
const double MAX_LOOKAHEAD_RATIO = 0.85;
const int    BAND_HEIGHT = 50;
const double MAX_STEER_ANGLE_DEG = 45.0;   // direksiyon normalizasyonu
const double STEER_SIGN = 1.0;             // simulatorde ters donerse -1.0 yap

const string LANE_SELECT_MODE = "INDEX";
const int    PREFERRED_LANE_INDEX = -1;

// ============================================================
// KAMERA MODELI (yer duzlemi, pinhole) - KENDI KAMERANA GORE AYARLA
// Z (ileri mesafe) = H * f / (y - y_horizon)
// lateral (m)      = (x - cx) * H / (y - y_horizon)
// ============================================================
const double CAM_HEIGHT_M = 1.06;          // Unity: kameranin yerden yuksekligi
const double CAM_FOCAL_PX = 469.2;         // (720/2) / tan(75deg/2), dikey FOV 75
const double HORIZON_Y_PX = HEIGHT * 0.5;

// ============================================================
// KONTROLCU / HIZ PARAMETRELERI
// ============================================================
const double WHEELBASE_M = 2.034;
const double MIN_LOOKAHEAD_M = 4.0;
const double MAX_LOOKAHEAD_M = 9.0;
const double LOOKAHEAD_GAIN_S = 1.0;       // Ld = gain * v
const double MAX_SPEED_KMH = 60.0;
const double MIN_SPEED_KMH = 5.0;
const double JUNCTION_SPEED_CAP_KMH = 10.0;


// ============================================================
// KAVSAK PARAMETRELERI
// ============================================================
const double RIGHT_HAND_SIGN = -1.0;
const float DESTINATION_RADIUS = 1.5f;
const int JUNC_N = 16;

// Tek cizgi gorundugunde serit genisligi (metre). Unity'de iki serit cizgisi arasini olcup ayarla.
const double LANE_WIDTH_M = 3.0;

// Sahte cizgi eleme: komsu iki cizgi arasi bu aralikta degilse "serit" sayilmaz
const double LANE_MIN_WIDTH_M = 2.0;
const double LANE_MAX_WIDTH_M = 5.0;
// Zamansal kapi: serit hedefi bir karede bu kadar metreden fazla ziplarsa reddedilir
const double LANE_JUMP_GATE_M = 1.2;
const int    LANE_JUMP_MAX_REJECT = 6;    // ust uste bu kadar red sonrasi yeni hedef kabul edilir

struct ResizeParams {
    float scale;
    int wpad;
    int hpad;
    cv::Mat resized_img;
};

ResizeParams letterbox(const cv::Mat& img, int target_size = IMG_SIZE, int stride = STRIDE) {
    int img_w = img.cols;
    int img_h = img.rows;

    float scale = std::min((float)target_size / img_w, (float)target_size / img_h);
    int new_w = (int)std::round(img_w * scale);
    int new_h = (int)std::round(img_h * scale);

    int wpad = ((new_w + stride - 1) / stride * stride) - new_w;
    int hpad = ((new_h + stride - 1) / stride * stride) - new_h;

    cv::Mat resized;
    cv::resize(img, resized, cv::Size(new_w, new_h));

    cv::copyMakeBorder(resized, resized, hpad / 2, hpad - hpad / 2,
                       wpad / 2, wpad - wpad / 2, cv::BORDER_CONSTANT, cv::Scalar(114, 114, 114));

    return {scale, wpad, hpad, resized};
}

void scale_coords(Rect& box, float scale, int dw, int dh) {
    box.x = (int)round((box.x - dw) / scale);
    box.y = (int)round((box.y - dh) / scale);
    box.width = (int)round(box.width / scale);
    box.height = (int)round(box.height / scale);
}

std::vector<torch::Tensor> ivalue_to_tensor_vector(const c10::IValue& iv) {
    std::vector<torch::Tensor> out;
    if (iv.isTensor()) {
        out.push_back(iv.toTensor());
    } else if (iv.isTensorList()) {
        for (const auto& t : iv.toTensorList()) out.push_back(t);
    } else if (iv.isList()) {
        for (const auto& e : iv.toListRef()) out.push_back(e.toTensor());
    } else if (iv.isTuple()) {
        for (const auto& e : iv.toTuple()->elements()) out.push_back(e.toTensor());
    }
    return out;
}

torch::Tensor decode_predictions(const std::vector<torch::Tensor>& preds,
                                  const std::vector<torch::Tensor>& anchor_grid,
                                  torch::Device device) {
    std::vector<torch::Tensor> z;
    using namespace torch::indexing;

    for (size_t i = 0; i < preds.size(); i++) {
        torch::Tensor x = preds[i];
        int64_t bs = x.size(0);
        int64_t na, no, ny, nx;

        if (x.dim() == 5) {
            na = x.size(1); no = x.size(2); ny = x.size(3); nx = x.size(4);
            x = x.permute({0, 1, 3, 4, 2}).contiguous();
        } else if (x.dim() == 4) {
            na = anchor_grid[i].numel() / 2;
            ny = x.size(2); nx = x.size(3); no = x.size(1) / na;
            x = x.view({bs, na, no, ny, nx}).permute({0, 1, 3, 4, 2}).contiguous();
        } else {
            continue;
        }

        torch::Tensor y = torch::sigmoid(x);

        auto grid_ij = torch::meshgrid({torch::arange(ny, device), torch::arange(nx, device)}, "ij");
        torch::Tensor yv = grid_ij[0];
        torch::Tensor xv = grid_ij[1];
        torch::Tensor grid = torch::stack({xv, yv}, 2).view({1, 1, ny, nx, 2}).to(torch::kFloat).to(device);

        torch::Tensor ag = anchor_grid[i].to(device).to(torch::kFloat).view({1, na, 1, 1, 2});

        torch::Tensor xy = (y.index({Ellipsis, Slice(0, 2)}) * 2.0 - 0.5 + grid) * (double)DET_STRIDES[i];
        torch::Tensor wh = torch::pow(y.index({Ellipsis, Slice(2, 4)}) * 2.0, 2) * ag;
        torch::Tensor rest = y.index({Ellipsis, Slice(4, None)});

        torch::Tensor y_decoded = torch::cat({xy, wh, rest}, -1);
        z.push_back(y_decoded.reshape({bs, -1, no}));
    }
    return torch::cat(z, 1);
}

torch::Tensor non_max_suppression(torch::Tensor prediction, float conf_thres = 0.4f, float iou_thres = 0.45f) {
    if (prediction.dim() == 3) prediction = prediction[0];
    if (prediction.size(0) == 0) return torch::empty({0, 6});

    torch::Tensor obj_conf = prediction.select(1, 4);
    torch::Tensor scores;
    if (prediction.size(1) > 5) {
        auto cls_slice = prediction.slice(1, 5, prediction.size(1));
        auto max_cls = torch::max(cls_slice, 1);
        scores = obj_conf * std::get<0>(max_cls);
    } else {
        scores = obj_conf;
    }

    auto keep_mask = scores > conf_thres;
    prediction = prediction.index({keep_mask});
    scores = scores.index({keep_mask});

    if (prediction.size(0) == 0) return torch::empty({0, 6});

    auto order = torch::argsort(scores, 0, true);
    prediction = prediction.index({order});

    std::vector<torch::Tensor> keep_boxes;
    while (prediction.size(0) > 0) {
        keep_boxes.push_back(prediction[0].unsqueeze(0));
        if (prediction.size(0) == 1) break;

        auto box1 = prediction[0].narrow(0, 0, 4);
        auto boxes = prediction.narrow(0, 1, prediction.size(0) - 1).narrow(1, 0, 4);

        auto x1 = torch::max(box1[0] - box1[2] / 2, boxes.select(1, 0) - boxes.select(1, 2) / 2);
        auto y1 = torch::max(box1[1] - box1[3] / 2, boxes.select(1, 1) - boxes.select(1, 3) / 2);
        auto x2 = torch::min(box1[0] + box1[2] / 2, boxes.select(1, 0) + boxes.select(1, 2) / 2);
        auto y2 = torch::min(box1[1] + box1[3] / 2, boxes.select(1, 1) + boxes.select(1, 3) / 2);

        auto inter = torch::max(torch::zeros_like(x2 - x1), x2 - x1) * torch::max(torch::zeros_like(y2 - y1), y2 - y1);
        auto area1 = box1[2] * box1[3];
        auto area2 = boxes.select(1, 2) * boxes.select(1, 3);
        auto union_area = area1 + area2 - inter;
        auto iou = inter / (union_area + 1e-6);

        auto mask = iou <= iou_thres;
        prediction = prediction.narrow(0, 1, prediction.size(0) - 1).index({mask});
    }

    if (keep_boxes.empty()) return torch::empty({0, 6});
    return torch::cat(keep_boxes, 0);
}

cv::Mat get_driving_area_mask(torch::Tensor da_seg, const ResizeParams& params, int original_h, int original_w) {
    int h_start = params.hpad / 2;
    int h_end = da_seg.size(2) - (params.hpad - h_start);
    int w_start = params.wpad / 2;
    int w_end = da_seg.size(3) - (params.wpad - w_start);

    da_seg = da_seg.slice(2, h_start, h_end).slice(3, w_start, w_end);
    auto interp_options = torch::nn::functional::InterpolateFuncOptions()
                          .size(std::vector<int64_t>({original_h, original_w}))
                          .mode(torch::kBilinear)
                          .align_corners(false);

    torch::Tensor da_interp = torch::nn::functional::interpolate(da_seg, interp_options);

    torch::Tensor da_mask = std::get<1>(torch::max(da_interp, 1))
                            .squeeze(0)
                            .to(torch::kByte)
                            .cpu()
                            .contiguous();

    return cv::Mat(original_h, original_w, CV_8UC1, da_mask.data_ptr()).clone();
}

cv::Mat get_lane_line_mask(torch::Tensor ll_seg, const ResizeParams& params, int original_h, int original_w) {
    int h_start = params.hpad / 2;
    int h_end = ll_seg.size(2) - (params.hpad - h_start);
    int w_start = params.wpad / 2;
    int w_end = ll_seg.size(3) - (params.wpad - w_start);

    ll_seg = ll_seg.slice(2, h_start, h_end).slice(3, w_start, w_end);
    auto interp_options = torch::nn::functional::InterpolateFuncOptions()
                          .size(std::vector<int64_t>({original_h, original_w}))
                          .mode(torch::kBilinear)
                          .align_corners(false);

    torch::Tensor ll_interp = torch::nn::functional::interpolate(ll_seg, interp_options);

    torch::Tensor ll_mask = (ll_interp.size(1) > 1) ?
                        std::get<1>(torch::max(ll_interp, 1)) :
                        torch::round(ll_interp);

    ll_mask = ll_mask.squeeze(0)
                .to(torch::kByte)
                .cpu()
                .contiguous();

    return cv::Mat(original_h, original_w, CV_8UC1, ll_mask.data_ptr()).clone();
}

void detect_lane_lines_and_centers(const cv::Mat& ll_mask, int frame_h, int frame_w, int lookahead_y,
                                    std::vector<int>& detected_lines_x, std::vector<int>& lane_centers) {
    detected_lines_x.clear();
    lane_centers.clear();

    int y_min = std::max(0, lookahead_y - BAND_HEIGHT / 2);
    int y_max = std::min(frame_h, lookahead_y + BAND_HEIGHT / 2);
    if (y_max <= y_min) return;

    cv::Mat roi = ll_mask(cv::Range(y_min, y_max), cv::Range(0, frame_w));

    cv::Mat projection;
    cv::reduce(roi, projection, 0, cv::REDUCE_MAX);
    const uchar* proj = projection.ptr<uchar>(0);

    const int min_line_width = 3;
    bool in_run = false;
    int run_start = 0;

    for (int x = 0; x <= frame_w; x++) {
        bool on = (x < frame_w) && (proj[x] > 0);
        if (on && !in_run) {
            run_start = x;
            in_run = true;
        } else if (!on && in_run) {
            int run_end = x;
            if ((run_end - run_start) >= min_line_width) {
                detected_lines_x.push_back((run_start + run_end) / 2);
            }
            in_run = false;
        }
    }

    std::sort(detected_lines_x.begin(), detected_lines_x.end());

    // Komsu iki cizgi arasi gercek (metre) genislik makul degilse sahte cizgi say, atla
    double row_dy = std::max(1.0, (double)lookahead_y - HORIZON_Y_PX);
    for (size_t i = 0; i + 1 < detected_lines_x.size(); i++) {
        double width_m = (detected_lines_x[i + 1] - detected_lines_x[i]) * CAM_HEIGHT_M / row_dy;
        if (width_m < LANE_MIN_WIDTH_M || width_m > LANE_MAX_WIDTH_M) continue;
        lane_centers.push_back((detected_lines_x[i] + detected_lines_x[i + 1]) / 2);
    }
}

// ============================================================
// GEOMETRI
// Konvansiyon: yaw=0 -> +Y yonu. heading = (sin yaw, cos yaw).
// Sag vektor = (cos yaw, -sin yaw) = (heading.y, -heading.x).
// ============================================================
struct Point2D {
    double x;
    double y;
};
Point2D heading_dir{0.0, 1.0};

void set_heading_from_yaw_deg(double yaw_deg) {
    double yaw_rad = yaw_deg * PI / 180.0;
    heading_dir.x = std::sin(yaw_rad);
    heading_dir.y = std::cos(yaw_rad);
}

// ============================================================
// KAMERA: piksel <-> dunya (yer duzlemi)
// ============================================================
// Ileri mesafe Ld (m) -> goruntu satiri
int distance_to_row(double ld_m) {
    double y = HORIZON_Y_PX + CAM_HEIGHT_M * CAM_FOCAL_PX / std::max(ld_m, 0.5);
    return (int)std::clamp(y, HEIGHT * MIN_LOOKAHEAD_RATIO, HEIGHT * MAX_LOOKAHEAD_RATIO);
}

// Goruntu satiri -> ileri mesafe (m)
double row_to_distance(int row_px) {
    double dy = std::max(1.0, (double)row_px - HORIZON_Y_PX);
    return CAM_HEIGHT_M * CAM_FOCAL_PX / dy;
}

// O satirdaki piksel x -> yanal ofset (m), sag pozitif
double px_to_lateral_m(double x_px, int row_px) {
    double dy = std::max(1.0, (double)row_px - HORIZON_Y_PX);
    return (x_px - WIDTH / 2.0) * CAM_HEIGHT_M / dy;
}

struct TargetResult {
    double target_x;
    std::string mode;
};

bool isStarted=false;
bool destinationReached=false;
std::vector<std::array<float,4>> cacheGPSWaypoints;

// Zamansal kapi durumu (yanal ofset metre cinsinden, satir degisse de karsilastirilabilir)
static double g_last_lat_m = 0.0;
static bool   g_last_lat_valid = false;
static int    g_lat_reject = 0;

TargetResult select_target_point(const std::vector<int>& detected_lines,
                                  const std::vector<int>& lane_centers,
                                  const cv::Mat& da_mask,
                                  int frame_h, int frame_w, int lookahead_y,
                                  double prev_target_x) {
    int car_x = frame_w / 2;

    {
        if (!lane_centers.empty()) {
            double target_x;
            if (LANE_SELECT_MODE == "INDEX") {
                int idx = PREFERRED_LANE_INDEX;
                if (idx < 0) idx = (int)lane_centers.size() + idx;
                idx = std::clamp(idx, 0, (int)lane_centers.size() - 1);
                target_x = lane_centers[idx];
            } else {
                target_x = *std::min_element(lane_centers.begin(), lane_centers.end(),
                    [prev_target_x](int a, int b) {
                        return std::abs(a - prev_target_x) < std::abs(b - prev_target_x);
                    });
            }
            // Zamansal kapi: ani yanal sicramayi (sahte cizgi) reddet, son kararli hedefi tut
            double row_dy = std::max(1.0, (double)lookahead_y - HORIZON_Y_PX);
            double lat_m = (target_x - car_x) * CAM_HEIGHT_M / row_dy;
            if (g_last_lat_valid && std::abs(lat_m - g_last_lat_m) > LANE_JUMP_GATE_M &&
                g_lat_reject < LANE_JUMP_MAX_REJECT) {
                g_lat_reject++;
                double held_x = car_x + g_last_lat_m * row_dy / CAM_HEIGHT_M;
                return {held_x, "LANE_JUMP_REJECTED"};
            }
            g_lat_reject = 0;
            g_last_lat_m = lat_m;
            g_last_lat_valid = true;
            return {target_x, "LANE_LINE_TRACKING"};
        }

        if (detected_lines.size() == 1) {
            int line_x = detected_lines[0];
            // Sabit piksel yerine metre: o satirdaki gercek serit genisligi (yakin satirda cok daha genis)
            double row_dy = std::max(1.0, (double)lookahead_y - HORIZON_Y_PX);
            int default_lane_width = (int)(LANE_WIDTH_M * row_dy / CAM_HEIGHT_M);
            double target_x = (line_x < car_x) ? (line_x + default_lane_width / 2.0)
                                                : (line_x - default_lane_width / 2.0);
            return {target_x, "SINGLE_LINE_FALLBACK"};
        }

        int y_min = std::max(0, lookahead_y - BAND_HEIGHT / 2);
        int y_max = std::min(frame_h, lookahead_y + BAND_HEIGHT / 2);

        long long sum_x = 0;
        long long count = 0;
        if (y_max > y_min) {
            cv::Mat roi_da = da_mask(cv::Range(y_min, y_max), cv::Range(0, frame_w));
            for (int y = 0; y < roi_da.rows; y++) {
                const uchar* row = roi_da.ptr<uchar>(y);
                for (int x = 0; x < roi_da.cols; x++) {
                    if (row[x] > 0) { sum_x += x; count++; }
                }
            }
        }
        double target_x = (count > 0) ? (double)sum_x / (double)count : (double)car_x;
        return {target_x, count < 100 ? "LOST" : "DRIVING_AREA_FALLBACK"};
    }

}

std::vector<std::array<float, 4>> GetGPSWaypoint(float* gps_ptr) {
    std::vector<std::array<float, 4>> wp;
    size_t max_wp = (GPS_SIZE / sizeof(float) - 2) / 4;
    size_t count = (gps_ptr[1] > 0.0f) ? (size_t)gps_ptr[1] : 0;
    if (count > max_wp) return {};
    for (size_t i = 0; i < count; i++) {
        size_t index = 2 + i * 4;
        wp.push_back({
            gps_ptr[index],
            gps_ptr[index + 1],
            gps_ptr[index + 2],
            gps_ptr[index + 3]
        });
    }
    return wp;
}

struct VehicleState {
    double x;         // Metre
    double y;         // Metre
    double yaw;       // Radyan
    double speed_ms;  // Anlik hiz (m/s)
};

constexpr double kmh_to_ms(double kmh) { return kmh / 3.6; }
constexpr double ms_to_kmh(double ms) { return ms * 3.6; }

// ============================================================
// Regulated Pure Pursuit
// Cikis: normalize direksiyon [-1, 1] (sag +) ve hedef hiz (m/s)
// ============================================================
class RegulatedPurePursuit {
private:
    double wheelbase_;
    double min_look_ahead_;
    double max_look_ahead_;
    double look_ahead_gain_;
    double max_speed_;
    double min_speed_;
    double max_steer_rad_;

public:
    RegulatedPurePursuit(double wheelbase, double min_la, double max_la, double la_gain,
                         double max_speed_ms, double min_speed_ms, double max_steer_deg)
        : wheelbase_(wheelbase), min_look_ahead_(min_la), max_look_ahead_(max_la),
          look_ahead_gain_(la_gain), max_speed_(max_speed_ms), min_speed_(min_speed_ms),
          max_steer_rad_(max_steer_deg * PI / 180.0) {}

    // Fiziksel ileri bakis mesafesi L_d (hiza bagli)
    double lookAheadDistance(double speed_ms) const {
        return std::clamp(speed_ms * look_ahead_gain_, min_look_ahead_, max_look_ahead_);
    }

    void calculateControl(const VehicleState& state, const Point2D& goal,
                          double& out_steering, double& out_target_speed) const
    {
        double dx = goal.x - state.x;
        double dy = goal.y - state.y;

        // Sag pozitif yanal ofset (arac eksenine gore)
        double x_local = std::cos(state.yaw) * dx - std::sin(state.yaw) * dy;

        // Gercek hedef mesafesi (L_d^2), formulde varsayilan degil
        double ld2 = std::max(dx * dx + dy * dy, 0.25);

        double curvature = 2.0 * x_local / ld2;
        double delta = std::atan(curvature * wheelbase_);   // = atan2(2*L*x, Ld^2)

        out_steering = std::clamp(delta / max_steer_rad_, -1.0, 1.0);

        double regulated = std::sqrt(3.1 / std::max(0.001, std::abs(curvature)));
        out_target_speed = std::clamp(regulated, min_speed_, max_speed_);
    }
};

void loadRoute(float* gps_ptr) {
    cacheGPSWaypoints=GetGPSWaypoint(gps_ptr);
    g_last_lat_valid=false;
    g_lat_reject=0;
    destinationReached=false;
    isStarted=!cacheGPSWaypoints.empty();
}

struct SharedMemHandle {
    HANDLE mapping = nullptr;
    void* view = nullptr;
};

bool open_shared_mem(const char* name, size_t size, DWORD protect, DWORD mapAccess, SharedMemHandle& out) {
    out.mapping = OpenFileMappingA(mapAccess, FALSE, name);
    if (!out.mapping) {
        cerr << "HATA: Unity Play gerekli / OpenFileMappingA basarisiz (" << name << "), GetLastError=" << GetLastError() << endl;
        return false;
    }
    out.view = MapViewOfFile(out.mapping, mapAccess, 0, 0, size);
    if (!out.view) {
        cerr << "HATA: MapViewOfFile basarisiz (" << name << "), GetLastError=" << GetLastError() << endl;
        CloseHandle(out.mapping);
        out.mapping = nullptr;
        return false;
    }
    return true;
}

void close_shared_mem(SharedMemHandle& h) {
    if (h.view) UnmapViewOfFile(h.view);
    if (h.mapping) CloseHandle(h.mapping);
    h.view = nullptr;
    h.mapping = nullptr;
}

#include "ControlBus.hpp"
#include "LaneFit.hpp"
#include "RouteGuide.hpp"
int main() {
    cv::utils::logging::setLogLevel(cv::utils::logging::LOG_LEVEL_SILENT);

    try {
        torch::Device device(torch::kCPU);
        if (torch::cuda::is_available()) {
            device = torch::Device(torch::kCUDA, 0);
            cout << "CUDA bulundu, GPU kullaniliyor..." << endl;
        }

        std::ifstream model_stream(MODEL_PATH, std::ios::binary);
        if (!model_stream.is_open()) {
            cerr << "HATA: Model dosyasi bulunamadi!" << endl;
            return -1;
        }

        cout << "Model yukleniyor..." << endl;
        torch::jit::script::Module model = torch::jit::load(model_stream, device);
        model.to(device);
        model.eval();
        cout << "Model basariyla yuklendi!" << endl;

        SharedMemHandle imageShm, controlShm, gpsShm;
        if (!open_shared_mem(IMAGE_SHM_NAME, 2*FRAME_SIZE, PAGE_READONLY, FILE_MAP_READ, imageShm)) return -1;
        if (!open_shared_mem(CONTROL_SHM_NAME, CONTROL_SIZE, PAGE_READWRITE, FILE_MAP_ALL_ACCESS, controlShm)) {
            close_shared_mem(imageShm);
            return -1;
        }
        if (!open_shared_mem(GPS_SHM_NAME, GPS_SIZE, PAGE_READWRITE, FILE_MAP_ALL_ACCESS, gpsShm)) {
            close_shared_mem(imageShm);
            close_shared_mem(controlShm);
            return -1;
        }
        cout << "Shared memory baglantilari hazir." << endl;

        ControlBus bus(imageShm.view, controlShm.view, gpsShm.view);
        cv::Mat img_view(HEIGHT, WIDTH, CV_8UC3);
        float ctrl_ptr[6]{};
        std::array<float, GPS_SIZE/4> route{};
        RegulatedPurePursuit controller(WHEELBASE_M, MIN_LOOKAHEAD_M, MAX_LOOKAHEAD_M, LOOKAHEAD_GAIN_S,
                                        kmh_to_ms(MAX_SPEED_KMH), kmh_to_ms(MIN_SPEED_KMH),
                                        MAX_STEER_ANGLE_DEG);

        auto prev_time = std::chrono::steady_clock::now();
        double fps = 0.0;
        TargetResult prvs_Target{ WIDTH / 2.0, "INIT" };

        torch::NoGradGuard no_grad;
        RouteGuide guide;
        auto stoppedSince = std::chrono::steady_clock::time_point{};
        while (true) {
            if (!bus.read(img_view.data, ctrl_ptr, route.data())) {
                if (waitKey(5) == 'q') break;
                Sleep(2);
                continue;
            }
            if (bus.newRoute) {
                loadRoute(route.data());
                guide.reset(cacheGPSWaypoints);
                prvs_Target = { WIDTH / 2.0, "INIT" };
                stoppedSince = {};
            }
            if (!isStarted) {
                bus.send(0,0);
                if (waitKey(1) == 'q') break;
                continue;
            }
            // Arac durumu ve yon
            VehicleState state;
            state.x = ctrl_ptr[2];
            state.y = ctrl_ptr[3];
            state.yaw = ctrl_ptr[4] * PI / 180.0;
            state.speed_ms = std::max(0.0, (double)ctrl_ptr[5]);
            set_heading_from_yaw_deg(ctrl_ptr[4]);

            // Varis / kavsak girisi
            const auto ref=guide.track(state);
            if(ref.arrived) destinationReached=true;
            if (destinationReached) {
                bus.send(0,0);
                auto now = std::chrono::steady_clock::now();
                if (state.speed_ms > 0.15) stoppedSince = {};
                else if (!stoppedSince.time_since_epoch().count()) stoppedSince = now;
                else if (now - stoppedSince >= std::chrono::seconds(1)) {
                    isStarted = false;
                    cout << "Hedefe varildi." << endl;
                }
                if (waitKey(1) == 'q') break;
                continue;
            }

            cv::Mat frame;
            cv::cvtColor(img_view, frame, cv::COLOR_RGB2BGR);
            cv::flip(frame, frame, 0);
            auto paint=paintedCenter(frame);

            // Fiziksel L_d -> goruntu satiri; satirin gercek mesafesi hedefte kullanilir
            double ld_m = controller.lookAheadDistance(state.speed_ms);

            int lookahead_y = distance_to_row(ld_m);
            double ld_row_m = row_to_distance(lookahead_y);
            ResizeParams params = letterbox(frame, IMG_SIZE, STRIDE);
            Mat img;
            cvtColor(params.resized_img, img, COLOR_BGR2RGB);

            torch::Tensor img_tensor = torch::from_blob(img.isContinuous() ? img.data : img.clone().data, {img.rows, img.cols, 3}, torch::kByte).clone();
            img_tensor = img_tensor.permute({2, 0, 1}).unsqueeze(0).to(device).to(torch::kFloat) / 255.0;

            auto output = model.forward({img_tensor});
            auto tuple_val = output.toTuple();

            c10::IValue det_head = tuple_val->elements()[0];
            torch::Tensor da_seg = tuple_val->elements()[1].toTensor();
            torch::Tensor ll_seg = tuple_val->elements()[2].toTensor();

            torch::Tensor pred;
            if (det_head.isTensor()) {
                pred = det_head.toTensor();
            } else {
                auto det_tuple = det_head.toTuple();
                auto preds_vec = ivalue_to_tensor_vector(det_tuple->elements()[0]);
                auto anchors_vec = ivalue_to_tensor_vector(det_tuple->elements()[1]);
                pred = decode_predictions(preds_vec, anchors_vec, device);
            }

            pred = non_max_suppression(pred, CONF_THRES, IOU_THRES);

            if (pred.size(0) > 0) {
                pred = pred.cpu();
                for (int i = 0; i < pred.size(0); i++) {
                    Rect box((int)(pred[i][0].item<float>() - pred[i][2].item<float>() / 2),
                             (int)(pred[i][1].item<float>() - pred[i][3].item<float>() / 2),
                             (int)pred[i][2].item<float>(), (int)pred[i][3].item<float>());
                    scale_coords(box, params.scale, params.wpad / 2, params.hpad / 2);
                    rectangle(frame, box, Scalar(0, 255, 255), 2, LINE_AA);
                }
            }

            Mat da_mat = get_driving_area_mask(da_seg, params, frame.rows, frame.cols);
            Mat ll_mat = get_lane_line_mask(ll_seg, params, frame.rows, frame.cols);

            Mat color_mask = Mat::zeros(frame.size(), frame.type());
            color_mask.setTo(Scalar(0, 255, 0), da_mat > 0);
            color_mask.setTo(Scalar(0, 0, 255), ll_mat > 0);
            addWeighted(frame, 1.0, color_mask, 0.5, 0, frame);

            std::vector<int> detected_lines, lane_centers;
            detect_lane_lines_and_centers(ll_mat, frame.rows, frame.cols, lookahead_y, detected_lines, lane_centers);

            TargetResult tr = select_target_point(detected_lines, lane_centers, da_mat,
                                                  frame.rows, frame.cols, lookahead_y,
                                                  prvs_Target.target_x);

            prvs_Target=tr;
            Point2D goal=ref.goal;
            double limit=ref.limit;
            if(ref.junction){
                g_last_lat_valid=false; g_lat_reject=0;
                tr.mode="GPS_JUNCTION";
            }else if(paint && tr.mode!="LOST" &&
                     std::abs((goal.x-state.x)*heading_dir.y-(goal.y-state.y)*heading_dir.x-*paint)<0.36){
                // Use only when the independent paint estimate agrees with the GPS tangent.
                tr.mode="PAINT_GPS";
                goal.x+=heading_dir.y*0.15*(*paint);
                goal.y-=heading_dir.x*0.15*(*paint);
            }else if(tr.mode=="LANE_LINE_TRACKING"){
                tr.target_x=fitLane(ll_mat,lookahead_y,tr.target_x);
                double lane=px_to_lateral_m(tr.target_x,lookahead_y);
                double lateral=(goal.x-state.x)*heading_dir.y-(goal.y-state.y)*heading_dir.x;
                // Bound camera corrections when markings and route disagree.
                double adjust=std::clamp((lane-lateral)*0.24,-0.24,0.24);
                goal.x+=heading_dir.y*adjust;
                goal.y-=heading_dir.x*adjust;
            }else if(tr.mode=="LOST") limit=0;
            else limit=std::min(limit,tr.mode=="DRIVING_AREA_FALLBACK"?10.:20.);
            VehicleState rear=state;
            rear.x-=0.975*heading_dir.x;
            rear.y-=0.975*heading_dir.y;
            double steer_norm=0,target_speed_ms=0;
            controller.calculateControl(rear,goal,steer_norm,target_speed_ms);
            float steering_f=(float)std::clamp(steer_norm*STEER_SIGN,-1.,1.);
            float throttle_f=(float)std::min(limit,ms_to_kmh(target_speed_ms));
            // Keep the requested speed within one acceleration step of actual speed.
            throttle_f=std::min(throttle_f,float(3.6*state.speed_ms+5.5));
            bus.send(steering_f,throttle_f);

            auto now_time = std::chrono::steady_clock::now();
            double frame_dt = std::chrono::duration<double>(now_time - prev_time).count();
            prev_time = now_time;
            double inst_fps = (frame_dt > 0.0) ? (1.0 / frame_dt) : 0.0;
            fps = (fps > 0.0) ? (fps * 0.9 + inst_fps * 0.1) : inst_fps;

            cv::line(frame, Point(0, lookahead_y), Point(WIDTH, lookahead_y), Scalar(255, 255, 0), 2);

            for (int lx : detected_lines) {
                cv::line(frame, Point(lx, lookahead_y - 15), Point(lx, lookahead_y + 15), Scalar(0, 0, 255), 3);
            }
            for (int cx : lane_centers) {
                cv::circle(frame, Point(cx, lookahead_y), 6, Scalar(255, 0, 0), -1);
            }

            // Mini-harita (radar)
            int minimap_size = 250;
            int minimap_margin = 20;
            cv::Rect minimap_roi(WIDTH - minimap_size - minimap_margin, minimap_margin, minimap_size, minimap_size);

            cv::Mat overlay;
            frame.copyTo(overlay);
            cv::rectangle(overlay, minimap_roi, cv::Scalar(0, 0, 0), -1);
            cv::addWeighted(overlay, 0.6, frame, 0.4, 0, frame);
            cv::rectangle(frame, minimap_roi, cv::Scalar(255, 255, 255), 2);

            int center_x = minimap_roi.x + minimap_size / 2;
            int center_y = minimap_roi.y + minimap_size * 3 / 4;

            cv::circle(frame, cv::Point(center_x, center_y), 6, cv::Scalar(255, 255, 0), -1);
            cv::putText(frame, "Arac", cv::Point(center_x + 10, center_y), FONT_HERSHEY_SIMPLEX, 0.4, cv::Scalar(255, 255, 0), 1);

            if (ref.junction) {
                double car_x = ctrl_ptr[2];
                double car_y = ctrl_ptr[3];
                double scale = 8.0;

                Point2D right_hat{ -heading_dir.y * RIGHT_HAND_SIGN, heading_dir.x * RIGHT_HAND_SIGN };
                std::vector<cv::Point> curve_pts;

                for (int i = 0; i < JUNC_N; i++) {
                    auto pt=guide.at(ref.s+15.*i/JUNC_N);
                    double dx = pt.x - car_x;
                    double dy = pt.y - car_y;

                    double local_x = dx * right_hat.x + dy * right_hat.y;
                    double local_y = dx * heading_dir.x + dy * heading_dir.y;

                    int px = center_x + (int)(local_x * scale);
                    int py = center_y - (int)(local_y * scale);

                    if (px >= minimap_roi.x && px <= minimap_roi.x + minimap_size &&
                        py >= minimap_roi.y && py <= minimap_roi.y + minimap_size) {
                        curve_pts.push_back(cv::Point(px, py));
                    }
                }

                for (size_t i = 0; i < curve_pts.size(); i++) {
                    if (i + 1 < curve_pts.size()) {
                        cv::line(frame, curve_pts[i], curve_pts[i + 1], cv::Scalar(0, 0, 255), 2, cv::LINE_AA);
                    }
                    cv::circle(frame, curve_pts[i], 2, cv::Scalar(255, 0, 255), -1);
                }

                if (!curve_pts.empty()) {
                    cv::circle(frame, curve_pts.back(), 5, cv::Scalar(0, 255, 0), -1);
                }
            }

            char buf[160];
            snprintf(buf, sizeof(buf), "FPS: %.1f | %s | Ld: %.1fm | %.0f km/h",
                     fps, tr.mode.c_str(), ld_row_m, (double)throttle_f);
            cv::putText(frame, buf, Point(20, 35), FONT_HERSHEY_SIMPLEX, 0.7, Scalar(0, 255, 0), 2);

            imshow("VIDEO", frame);
            if (waitKey(1) == 'q') break;
        }

        bus.send(0,0);
        close_shared_mem(imageShm);
        close_shared_mem(controlShm);
        close_shared_mem(gpsShm);
        destroyAllWindows();

    } catch (const std::exception& e) {
        cerr << "\nHata: " << e.what() << endl;
        return -1;
    }
    return 0;
}