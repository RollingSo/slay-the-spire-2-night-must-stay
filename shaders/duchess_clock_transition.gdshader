shader_type canvas_item;
render_mode unshaded;
uniform float threshold : hint_range(0.0, 1.0) = 0.0;
uniform bool revealing = false;
uniform sampler2D dial : filter_linear, repeat_disable;

varying vec2 local;
varying vec2 ticks_uv;
varying vec4 axes;
varying vec4 timing;

vec2 turn(vec2 p, float a) {
    float s = sin(a), c = cos(a);
    return vec2(c*p.x-s*p.y, s*p.x+c*p.y);
}
void vertex() {
    // Screen-space geometry and trigonometry are constant across each triangle.
    vec2 span = abs(vec2(2.0/SCREEN_MATRIX[0][0], 2.0/SCREEN_MATRIX[1][1]));
    vec2 pixels = span;
    span /= min(span.x, span.y);
    float arrive = smoothstep(0.0,0.42,threshold);
    float depart = smoothstep(0.54,1.0,threshold);
    float spin = (revealing ? -1.0 : 1.0)*(1.0-arrive);
    float radius = 0.30 + 0.044*(1.0-arrive) + 0.055*depart;
    // Limit rasterization to the visible iris while the screen is mostly clear.
    float edge = mix(-0.04,0.31,arrive) + depart*(length(span)*0.5-0.27);
    vec2 extent = min(vec2(1.0),vec2(2.0*max(radius,edge+0.08*radius))/span);
    vec2 offset = (UV-0.5)*(extent-1.0);
    VERTEX += inverse(mat2(CANVAS_MATRIX*MODEL_MATRIX))*(offset*pixels);
    local = (UV-0.5)*extent*span/radius;
    ticks_uv = turn(local,spin*0.52-depart*0.12)*0.5+0.5;
    axes = vec4(turn(local,spin*4.15),turn(local,1.047+spin*0.34));
    float fade = smoothstep(0.015,0.23,threshold)*(1.0-smoothstep(0.56,0.84,threshold));
    timing = vec4(edge/radius,fade,0.35*(1.0-smoothstep(0.0,0.125,abs(threshold-0.49))),radius);
}
void fragment() {
    float d = length(local);
    float cover = 1.0-smoothstep(timing.x-0.08,timing.x+0.08,d);
    vec4 result = vec4(0.0,0.0,0.0,cover);
    if (d < 1.0 && timing.y > 0.0) {
        float aa = max(SCREEN_PIXEL_SIZE.x,SCREEN_PIXEL_SIZE.y)/timing.w;
        float ticks = textureLod(dial,ticks_uv,0.0).r;
        float ring = 1.0-smoothstep(0.003,0.003+aa,abs(d-0.724));
        vec2 hands = abs(axes.xz) + max(vec2(0.0),abs(axes.yw+vec2(0.30,0.195))-vec2(0.39,0.28));
        float dist = min(min(hands.x-0.007,hands.y-0.013),abs(d-0.05)-0.008);
        float gold = 1.0-smoothstep(-aa,aa,dist);
        float haze = max(0.0,1.0-abs(d-0.85)*7.0);
        vec3 light = timing.y*(vec3(0.65,0.87,1.0)*max(ticks,ring*0.66)
            + vec3(1.0,0.90,0.67)*gold
            + vec3(0.21,0.46,0.94)*(0.21*haze*haze + timing.z*max(0.0,1.0-d*2.3)));
        float opacity = max(cover,max(light.r,max(light.g,light.b)));
        result = vec4(light/max(0.0001,opacity),opacity);
    }
    COLOR = result;
}
