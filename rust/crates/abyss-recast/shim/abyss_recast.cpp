// The engine's entry points into Recast & Detour, built into the same library as them (see build.rs):
// what the Navigation package's C# calls, as C, since Recast's own API is C++. They are shaped for the
// package rather than for Recast: a bake is one call from a scene's triangles to a navmesh's data, cut
// into tiles as Recast's own demo cuts one whose obstacles are carved as the game plays
// (RecastDemo/Source/Sample_TempObstacles.cpp, handleBuild); what a game asks of a navmesh — a path's
// corners, the closest point on it, a ray along it, its triangles to draw — is one call each; and its
// agents walk it as Detour's crowd moves them (DetourCrowd), its obstacles cut into it by Detour's tile
// cache (DetourTileCache).
//
// Units. Positions are the world's, Y up, in meters; a triangle's corners counter-clockwise seen from
// the side it faces, as a mesh's are, so a floor faces up. Slopes are in degrees.
//
// Errors. A call that fails returns 0 (or a count below zero) and keeps why, in words, for
// abyss_recast_error: Recast's own error log for a bake, or what the call found wrong.

#include <Recast.h>
#include <RecastAlloc.h>
#include <DetourAlloc.h>
#include <DetourCommon.h>
#include <DetourCrowd.h>
#include <DetourNavMesh.h>
#include <DetourNavMeshBuilder.h>
#include <DetourNavMeshQuery.h>
#include <DetourTileCache.h>
#include <DetourTileCacheBuilder.h>

#include <algorithm>
#include <cfloat>
#include <cmath>
#include <cstdarg>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

#if defined(_WIN32)
#define ABYSS_RECAST_API extern "C" __declspec(dllexport)
#else
#define ABYSS_RECAST_API extern "C" __attribute__((visibility("default")))
#endif

// A link a bake is given, one of Detour's off-mesh connections: a way from one point of the navmesh to
// another that it cannot walk between, a gap to jump or a ledge to drop off, as the package's C#
// declares it. Each end is found on the navmesh within `Radius` across, and the agent's step up and down.
struct AbyssRecastLink
{
    float Start[3];
    float End[3];
    float Radius;
    int32_t Area;     // The area it counts as, 1 Walkable or one of the project's own.
    int32_t BothWays; // 1 where it is crossed from either end, 0 from Start to End alone.
    uint32_t Id;      // What says which link it is, as an agent crossing it reads.
};

// A box a bake is given that makes the floor within it an area: seen from above a convex shape of
// `PointCount` corners, three floats each of which Y is not read, from `MinY` up to `MaxY`.
struct AbyssRecastVolume
{
    float Points[8 * 3];
    int32_t PointCount;
    float MinY;
    float MaxY;
    int32_t Area; // 0 for none, Not Walkable; 1 Walkable, or one of the project's own.
};

namespace {

// What the last call that failed on this thread said.
thread_local std::string t_error;

void Fail(const char* format, ...)
{
    char said[512];
    va_list arguments;
    va_start(arguments, format);
    std::vsnprintf(said, sizeof(said), format, arguments);
    va_end(arguments);
    t_error = said;
}

// Recast's log, its errors kept as what went wrong; nothing timed.
class Context final : public rcContext
{
public:
    Context() : rcContext(true) { enableTimer(false); }

protected:
    void doLog(const rcLogCategory category, const char* message, const int length) override
    {
        if (category == RC_LOG_ERROR)
        {
            t_error.assign(message, static_cast<size_t>(length));
        }
    }
};

// Areas. A bake gives each floor an area, a number from 0 to 63 that its polygons keep: 0 is none, no
// floor, 1 Walkable, and 2 on the project's own, each with its cost a meter. A polygon's flag is its
// area's bit, which an agent's mask passes or not: Walkable the lowest, the project's own each its own
// up to area 16, and any past them Walkable's, as Detour flags a polygon in 16 bits.
constexpr unsigned char WalkableArea = 1;
constexpr int MaxAreas = 64;
constexpr unsigned short EveryArea = 0xffff;

unsigned short FlagOf(unsigned char area)
{
    return static_cast<unsigned short>(area >= 2 && area <= 16 ? 1u << (area - 1) : 1u);
}

// How many polygons a path is searched through, and how many nodes the search keeps.
constexpr int MaxPathPolygons = 512;
constexpr int MaxSearchNodes = 4096;

// How many cells across a tile of a bake is: what an obstacle makes built again, all of it, as it
// cuts into one or leaves it.
constexpr int TileCells = 64;

// How near, seen from above, an agent is to a corner of its path it has passed, in meters: the crowd's
// own (DetourPathCorridor.cpp, MIN_TARGET_DIST).
constexpr float PassedCorner = 0.01f;

// The most layers of floor a tile of the scene stacks, one over another, and how many it is expected
// to have on average, which the tile cache's room is made for.
constexpr int MaxLayers = 32;
constexpr int ExpectedLayersPerTile = 4;

// The most obstacles a navmesh has cut into it at once, and the most agents walking it.
constexpr int MaxObstacles = 256;
constexpr int MaxAgents = 512;

// The corners of a path an agent's remaining distance and drawing are worked out along.
constexpr int MaxAgentCorners = 256;

// What a bake's data begins with, `ATST`, and its version.
constexpr uint32_t SetMagic = static_cast<uint32_t>('A') << 24 | static_cast<uint32_t>('T') << 16 | static_cast<uint32_t>('S') << 8 | static_cast<uint32_t>('T');
constexpr int32_t SetVersion = 1;

// The most links a bake holds, Detour's off-mesh connections.
constexpr int MaxLinks = 4096;

// A bake's data: this, then each layer of each tile as a length (32 bits) and Detour's tile cache
// layer, as dtBuildTileCacheLayer made it, then its links' count (32 bits) and each link, as
// AbyssRecastLink lays one out.
struct SetHeader
{
    uint32_t Magic;
    int32_t Version;
    int32_t Layers;
    dtNavMeshParams Mesh;
    dtTileCacheParams Cache;
    float DetailDistance; // How far apart the floor's heights are sampled across a polygon, in meters; 0 for not at all.
    float DetailError;    // How far a polygon's surface may stray from them, in meters.
};

// A bake's layers are kept as they are: a pack compresses what it holds.
struct StoredAsIs final : public dtTileCacheCompressor
{
    int maxCompressedSize(const int bufferSize) override { return bufferSize; }

    dtStatus compress(const unsigned char* buffer, const int bufferSize, unsigned char* compressed, const int maxCompressedSize, int* compressedSize) override
    {
        if (bufferSize > maxCompressedSize)
        {
            return DT_FAILURE | DT_BUFFER_TOO_SMALL;
        }

        std::memcpy(compressed, buffer, static_cast<size_t>(bufferSize));
        *compressedSize = bufferSize;
        return DT_SUCCESS;
    }

    dtStatus decompress(const unsigned char* compressed, const int compressedSize, unsigned char* buffer, const int maxBufferSize, int* bufferSize) override
    {
        if (compressedSize > maxBufferSize)
        {
            return DT_FAILURE | DT_BUFFER_TOO_SMALL;
        }

        std::memcpy(buffer, compressed, static_cast<size_t>(compressedSize));
        *bufferSize = compressedSize;
        return DT_SUCCESS;
    }
};

// A navmesh's links as Detour's tiles are built with them, each array a value a link.
struct Links
{
    std::vector<float> Ends; // Start then End, three floats each.
    std::vector<float> Radii;
    std::vector<unsigned short> Flags;
    std::vector<unsigned char> Areas;
    std::vector<unsigned char> Directions;
    std::vector<unsigned int> Ids;
};

// The floor under each polygon of the tile `params` builds, followed as Recast's detail mesh follows it
// (rcBuildPolyMeshDetail): heights sampled `distance` apart across the polygon, its edges first, and
// kept where its surface strays from them by more than `error`, in meters. Detour's tile cache builds
// none (DetourTileCache.cpp, dtTileCache::buildNavMeshTile), leaving each polygon as flat as its
// corners, a meter above the ground in a terrain's hollow; so the floor is read again from the tile's
// layer, the one floor a tile keeps, as a heightfield of a span a cell joined as the layer joins
// them. A layer keeps each cell along its tile's edge as high as the one across it (RecastLayers.cpp,
// rcBuildHeightfieldLayers), so two tiles' detail meets along their edge. Null where the layer could
// not be read or the detail made, leaving the polygons flat.
rcPolyMeshDetail* Follow(dtTileCache* cache, const dtNavMeshCreateParams& params, float distance, float error)
{
    dtCompressedTile* tile = cache->getTileAt(params.tileX, params.tileY, params.tileLayer);
    dtTileCacheLayer* layer = nullptr;
    if (tile == nullptr || dtStatusFailed(dtDecompressTileCacheLayer(cache->getAlloc(), cache->getCompressor(), tile->data, tile->dataSize, &layer)))
    {
        return nullptr;
    }

    const int width = layer->header->width;
    const int height = layer->header->height;
    const int cells = width * height;
    int spans = 0;
    for (int i = 0; i < cells; ++i)
    {
        spans += layer->areas[i] != DT_TILECACHE_NULL_AREA ? 1 : 0;
    }

    rcCompactHeightfield* floor = rcAllocCompactHeightfield();
    rcPolyMesh* mesh = rcAllocPolyMesh();
    rcPolyMeshDetail* detail = rcAllocPolyMeshDetail();
    bool made = false;
    do
    {
        if (floor == nullptr || mesh == nullptr || detail == nullptr || spans == 0)
        {
            break;
        }

        floor->cells = static_cast<rcCompactCell*>(rcAlloc(sizeof(rcCompactCell) * static_cast<size_t>(cells), RC_ALLOC_TEMP));
        floor->spans = static_cast<rcCompactSpan*>(rcAlloc(sizeof(rcCompactSpan) * static_cast<size_t>(spans), RC_ALLOC_TEMP));
        mesh->verts = static_cast<unsigned short*>(rcAlloc(sizeof(unsigned short) * 3 * static_cast<size_t>(params.vertCount), RC_ALLOC_TEMP));
        mesh->polys = static_cast<unsigned short*>(rcAlloc(sizeof(unsigned short) * 2 * static_cast<size_t>(params.nvp * params.polyCount), RC_ALLOC_TEMP));
        mesh->regs = static_cast<unsigned short*>(rcAlloc(sizeof(unsigned short) * static_cast<size_t>(params.polyCount), RC_ALLOC_TEMP));
        if (floor->cells == nullptr || floor->spans == nullptr || mesh->verts == nullptr || mesh->polys == nullptr || mesh->regs == nullptr)
        {
            break;
        }

        floor->width = width;
        floor->height = height;
        floor->spanCount = spans;
        floor->cs = params.cs;
        floor->ch = params.ch;
        dtVcopy(floor->bmin, params.bmin);
        dtVcopy(floor->bmax, params.bmax);
        std::memset(floor->cells, 0, sizeof(rcCompactCell) * static_cast<size_t>(cells));
        int span = 0;
        for (int z = 0; z < height; ++z)
        {
            for (int x = 0; x < width; ++x)
            {
                const int i = x + z * width;
                if (layer->areas[i] == DT_TILECACHE_NULL_AREA)
                {
                    continue;
                }

                floor->cells[i].index = static_cast<unsigned int>(span);
                floor->cells[i].count = 1;
                rcCompactSpan& s = floor->spans[span++];
                s.y = layer->heights[i];
                s.reg = 0;
                s.h = 0;
                s.con = 0;
                // The layer's low four bits: joined to the cell that way, a floor of the same layer.
                for (int direction = 0; direction < 4; ++direction)
                {
                    const int ax = x + rcGetDirOffsetX(direction);
                    const int az = z + rcGetDirOffsetY(direction);
                    const bool joined = (layer->cons[i] & (1 << direction)) != 0 && ax >= 0 && az >= 0 && ax < width && az < height
                        && layer->areas[ax + az * width] != DT_TILECACHE_NULL_AREA;
                    rcSetCon(s, direction, joined ? 0 : RC_NOT_CONNECTED);
                }
            }
        }

        // No polygon's region is known, as a layer keeps none, so each finds its floor from its middle
        // outward, as Recast does a polygon made of several (getHeightData, RC_MULTIPLE_REGS).
        std::memcpy(mesh->verts, params.verts, sizeof(unsigned short) * 3 * static_cast<size_t>(params.vertCount));
        std::memcpy(mesh->polys, params.polys, sizeof(unsigned short) * 2 * static_cast<size_t>(params.nvp * params.polyCount));
        std::fill(mesh->regs, mesh->regs + params.polyCount, RC_MULTIPLE_REGS);
        mesh->nverts = params.vertCount;
        mesh->npolys = params.polyCount;
        mesh->maxpolys = params.polyCount;
        mesh->nvp = params.nvp;
        dtVcopy(mesh->bmin, params.bmin);
        dtVcopy(mesh->bmax, params.bmax);
        mesh->cs = params.cs;
        mesh->ch = params.ch;
        mesh->borderSize = 0;
        mesh->maxEdgeError = cache->getParams()->maxSimplificationError;

        // Its log off: what it says is no error of the call building the tile.
        rcContext quiet(false);
        made = rcBuildPolyMeshDetail(&quiet, *mesh, *floor, distance, error, *detail) && detail->nmeshes == params.polyCount;
    } while (false);

    rcFreePolyMesh(mesh);
    rcFreeCompactHeightfield(floor);
    dtFreeTileCacheLayer(cache->getAlloc(), layer);
    if (!made)
    {
        rcFreePolyMeshDetail(detail);
        return nullptr;
    }

    return detail;
}

// Each polygon a tile is built with flagged as its area is, its surface following the floor under it,
// and the navmesh's links given to it, which Detour keeps in the tile each starts in
// (dtCreateNavMeshData).
struct ByArea final : public dtTileCacheMeshProcess
{
    const Links* Joined = nullptr;
    // The tile cache whose layers the floor is read from again, and how closely it is followed, as
    // Follow takes them: a distance of 0 for not at all.
    dtTileCache* Cache = nullptr;
    float DetailDistance = 0.0f;
    float DetailError = 0.0f;
    // The detail of the tile last built, kept until the next: Detour copies it after process returns.
    rcPolyMeshDetail* Detail = nullptr;

    ByArea() = default;
    ByArea(const ByArea&) = delete;
    ByArea& operator=(const ByArea&) = delete;
    ~ByArea() override { rcFreePolyMeshDetail(Detail); }

    void process(dtNavMeshCreateParams* params, unsigned char* polyAreas, unsigned short* polyFlags) override
    {
        for (int i = 0; i < params->polyCount; ++i)
        {
            polyFlags[i] = FlagOf(polyAreas[i]);
        }

        rcFreePolyMeshDetail(Detail);
        Detail = Cache != nullptr && DetailDistance > 0.0f ? Follow(Cache, *params, DetailDistance, DetailError) : nullptr;
        if (Detail != nullptr)
        {
            params->detailMeshes = Detail->meshes;
            params->detailVerts = Detail->verts;
            params->detailVertsCount = Detail->nverts;
            params->detailTris = Detail->tris;
            params->detailTriCount = Detail->ntris;
            // Without its tree a tile bounds each polygon by its corners alone, which a point on the
            // floor of a hollow under it is outside of; the tree bounds it by its detail
            // (DetourNavMeshBuilder.cpp, createBVTree). The tree is asked only of a box reaching the
            // tile (Detour's queryPolygonsInTile, changed for it), so the tile reaches as high as its
            // detail, which Recast lifts a cell's height over the floor it samples.
            params->buildBvTree = true;
            for (int i = 0; i < Detail->nverts; ++i)
            {
                params->bmax[1] = dtMax(params->bmax[1], Detail->verts[i * 3 + 1]);
            }
        }

        if (Joined != nullptr && !Joined->Radii.empty())
        {
            params->offMeshConVerts = Joined->Ends.data();
            params->offMeshConRad = Joined->Radii.data();
            params->offMeshConFlags = Joined->Flags.data();
            params->offMeshConAreas = Joined->Areas.data();
            params->offMeshConDir = Joined->Directions.data();
            params->offMeshConUserID = Joined->Ids.data();
            params->offMeshConCount = static_cast<int>(Joined->Radii.size());
        }
    }
};

// The link an agent is crossing, which the crowd started it across and the package moves it over:
// the link's number, or -1 for none, and the ends it crosses from and to, on the navmesh.
struct Crossing
{
    int32_t Link = -1;
    float Start[3] = {0.0f, 0.0f, 0.0f};
    float End[3] = {0.0f, 0.0f, 0.0f};
};

// How Detour's crowd moves each agent across a link it reaches is kept by the crowd alone
// (dtCrowd::m_agentAnims, private, with no way to read it or stop it), and outlives the agent: an
// agent added where one was taken off mid-crossing is carried along the old crossing. So the shim
// reaches it the one way C++ allows from outside the class without changing Detour's source: an
// explicit instantiation may name a private member, and the function it defines hands the member
// back. With it the shim reads which link an agent was started across, its two ends, and stops the
// crowd's own straight hop for the package's crossing; and clears a slot's crossing as an agent is
// taken off or put on.
template <typename Tag, typename Tag::Member Pointer>
struct Reach
{
    friend typename Tag::Member MemberOf(Tag) { return Pointer; }
};

struct CrowdCrossings
{
    using Member = dtCrowdAgentAnimation* dtCrowd::*;
    friend Member MemberOf(CrowdCrossings);
};

template struct Reach<CrowdCrossings, &dtCrowd::m_agentAnims>;

dtCrowdAgentAnimation& CrossingOf(dtCrowd* crowd, int agent)
{
    return (crowd->*MemberOf(CrowdCrossings{}))[agent];
}

// A navmesh as abyss_recast_load makes it: its tiles, built by the tile cache from the bake's layers
// and again as obstacles cut into them, with its links; a query on it; and the crowd of agents walking
// it, made as the first is added, with the filters of the areas each kind of agent walks.
struct NavMesh
{
    dtNavMesh* Mesh = nullptr;
    dtNavMeshQuery* Query = nullptr;
    dtTileCache* Cache = nullptr;
    dtCrowd* Crowd = nullptr;
    dtQueryFilter Filter;
    dtTileCacheAlloc Alloc;
    StoredAsIs Compressor;
    Links Joined;
    ByArea Process;
    float AgentRadius = 0.0f;
    // What a meter of each area costs to walk, which every filter has.
    float Costs[MaxAreas];
    // The areas each of the crowd's filters passes, a kind of agent each; the first every area.
    unsigned short Masks[DT_CROWD_MAX_QUERY_FILTER_TYPE] = {};
    int MaskCount = 0;
    std::vector<Crossing> Crossings;
    // Whether an obstacle was cut in or taken out that the tiles may not show yet.
    bool Changing = false;
};

// A filter passing the areas `mask` flags, at the navmesh's costs.
void Fill(dtQueryFilter& filter, const NavMesh& navmesh, unsigned short mask)
{
    filter.setIncludeFlags(mask);
    filter.setExcludeFlags(0);
    for (int i = 0; i < MaxAreas; ++i)
    {
        filter.setAreaCost(i, navmesh.Costs[i]);
    }
}

// The crowd's filter of an agent walking the areas `mask` flags: the one made for them, or one made
// now; where there is room for no more, the first, of every area.
unsigned char FilterFor(NavMesh& navmesh, unsigned short mask)
{
    for (int i = 0; i < navmesh.MaskCount; ++i)
    {
        if (navmesh.Masks[i] == mask)
        {
            return static_cast<unsigned char>(i);
        }
    }

    if (navmesh.MaskCount == DT_CROWD_MAX_QUERY_FILTER_TYPE)
    {
        return 0;
    }

    const int made = navmesh.MaskCount++;
    navmesh.Masks[made] = mask;
    Fill(*navmesh.Crowd->getEditableFilter(made), navmesh, mask);
    return static_cast<unsigned char>(made);
}

void Free(NavMesh* navmesh)
{
    dtFreeCrowd(navmesh->Crowd);
    dtFreeTileCache(navmesh->Cache);
    dtFreeNavMeshQuery(navmesh->Query);
    dtFreeNavMesh(navmesh->Mesh);
    delete navmesh;
}

bool Finite(const float* values, int count)
{
    for (int i = 0; i < count; ++i)
    {
        if (!std::isfinite(values[i]))
        {
            return false;
        }
    }

    return true;
}

// The position of corner `corner` of a polygon's detail triangle: one of the polygon's own, or one
// the detail mesh added.
const float* DetailCorner(const dtMeshTile* tile, const dtPoly* polygon, const dtPolyDetail* detail, unsigned char corner)
{
    return corner < polygon->vertCount
        ? &tile->verts[polygon->verts[corner] * 3]
        : &tile->detailVerts[(detail->vertBase + (corner - polygon->vertCount)) * 3];
}

// The scene's triangles a tile is rasterized from, by tile, by their numbers: each triangle in every
// tile its box, grown by the tile's border, reaches.
std::vector<std::vector<int>> Buckets(const float* vertices, const int* triangles, int triangle_count, const float* origin, float tile_size, float border, int tiles_x, int tiles_z)
{
    std::vector<std::vector<int>> buckets(static_cast<size_t>(tiles_x) * static_cast<size_t>(tiles_z));
    for (int t = 0; t < triangle_count; ++t)
    {
        float low[2] = {FLT_MAX, FLT_MAX};
        float high[2] = {-FLT_MAX, -FLT_MAX};
        for (int k = 0; k < 3; ++k)
        {
            const float* corner = &vertices[triangles[t * 3 + k] * 3];
            low[0] = dtMin(low[0], corner[0]);
            low[1] = dtMin(low[1], corner[2]);
            high[0] = dtMax(high[0], corner[0]);
            high[1] = dtMax(high[1], corner[2]);
        }

        const int x0 = dtClamp(static_cast<int>(std::floor((low[0] - border - origin[0]) / tile_size)), 0, tiles_x - 1);
        const int x1 = dtClamp(static_cast<int>(std::floor((high[0] + border - origin[0]) / tile_size)), 0, tiles_x - 1);
        const int z0 = dtClamp(static_cast<int>(std::floor((low[1] - border - origin[2]) / tile_size)), 0, tiles_z - 1);
        const int z1 = dtClamp(static_cast<int>(std::floor((high[1] + border - origin[2]) / tile_size)), 0, tiles_z - 1);
        for (int z = z0; z <= z1; ++z)
        {
            for (int x = x0; x <= x1; ++x)
            {
                buckets[static_cast<size_t>(z) * static_cast<size_t>(tiles_x) + static_cast<size_t>(x)].push_back(t);
            }
        }
    }

    return buckets;
}

// What a bake is made from: the scene's triangles, each one's area, and the boxes that make areas.
struct Scene
{
    const float* Vertices;
    int VertexCount;
    const int32_t* Triangles;
    const unsigned char* Areas; // A triangle's area each, or null for Walkable all.
    const AbyssRecastVolume* Volumes;
    int VolumeCount;
};

// The layers of floor of one tile, as Recast's demo rasterizes them (rasterizeTileLayers), appended to
// `out` each as its length and its data: the triangles `bucket` numbers, each flat enough a floor of
// its area, and every box that reaches the tile making the floor in it its area, before the floor is
// kept the agent's radius off what it cannot walk. Returns how many, or -1 where a step failed.
int RasterizeTile(Context& context, const rcConfig& config, int tx, int tz, const Scene& scene, const std::vector<int>& bucket, std::vector<unsigned char>& out)
{
    StoredAsIs compressor;
    const float tile_size = static_cast<float>(config.tileSize) * config.cs;
    rcConfig tile = config;
    tile.bmin[0] = config.bmin[0] + static_cast<float>(tx) * tile_size - static_cast<float>(config.borderSize) * config.cs;
    tile.bmin[2] = config.bmin[2] + static_cast<float>(tz) * tile_size - static_cast<float>(config.borderSize) * config.cs;
    tile.bmax[0] = config.bmin[0] + static_cast<float>(tx + 1) * tile_size + static_cast<float>(config.borderSize) * config.cs;
    tile.bmax[2] = config.bmin[2] + static_cast<float>(tz + 1) * tile_size + static_cast<float>(config.borderSize) * config.cs;

    rcHeightfield* solid = rcAllocHeightfield();
    rcCompactHeightfield* compact = rcAllocCompactHeightfield();
    rcHeightfieldLayerSet* layers = rcAllocHeightfieldLayerSet();
    int made = -1;

    do
    {
        if (!rcCreateHeightfield(&context, *solid, tile.width, tile.height, tile.bmin, tile.bmax, tile.cs, tile.ch))
        {
            break;
        }

        const int count = static_cast<int>(bucket.size());
        std::vector<int> triangles(static_cast<size_t>(count) * 3);
        for (int i = 0; i < count; ++i)
        {
            std::memcpy(&triangles[static_cast<size_t>(i) * 3], &scene.Triangles[bucket[static_cast<size_t>(i)] * 3], sizeof(int) * 3);
        }

        // Flat enough is walkable, then the area its triangle is; Recast keeps the higher area where
        // two floors meet in one cell, so the project's own over Walkable.
        std::vector<unsigned char> areas(static_cast<size_t>(count), RC_NULL_AREA);
        rcMarkWalkableTriangles(&context, tile.walkableSlopeAngle, scene.Vertices, scene.VertexCount, triangles.data(), count, areas.data());
        for (int i = 0; i < count; ++i)
        {
            if (areas[static_cast<size_t>(i)] != RC_NULL_AREA)
            {
                areas[static_cast<size_t>(i)] = scene.Areas != nullptr ? scene.Areas[bucket[static_cast<size_t>(i)]] : WalkableArea;
            }
        }

        if (!rcRasterizeTriangles(&context, scene.Vertices, scene.VertexCount, triangles.data(), areas.data(), count, *solid, tile.walkableClimb))
        {
            break;
        }

        rcFilterLowHangingWalkableObstacles(&context, tile.walkableClimb, *solid);
        rcFilterLedgeSpans(&context, tile.walkableHeight, tile.walkableClimb, *solid);
        rcFilterWalkableLowHeightSpans(&context, tile.walkableHeight, *solid);
        if (!rcBuildCompactHeightfield(&context, tile.walkableHeight, tile.walkableClimb, *solid, *compact))
        {
            break;
        }

        // In the order given, so a later box's area is the floor's where boxes meet.
        for (int i = 0; i < scene.VolumeCount; ++i)
        {
            const AbyssRecastVolume& volume = scene.Volumes[i];
            rcMarkConvexPolyArea(&context, volume.Points, volume.PointCount, volume.MinY, volume.MaxY, static_cast<unsigned char>(volume.Area), *compact);
        }

        if (!rcErodeWalkableArea(&context, tile.walkableRadius, *compact)
            || !rcBuildHeightfieldLayers(&context, *compact, tile.borderSize, tile.walkableHeight, *layers))
        {
            break;
        }

        made = 0;
        for (int i = 0; i < dtMin(layers->nlayers, MaxLayers); ++i)
        {
            const rcHeightfieldLayer* layer = &layers->layers[i];
            dtTileCacheLayerHeader header{};
            header.magic = DT_TILECACHE_MAGIC;
            header.version = DT_TILECACHE_VERSION;
            header.tx = tx;
            header.ty = tz;
            header.tlayer = i;
            dtVcopy(header.bmin, layer->bmin);
            dtVcopy(header.bmax, layer->bmax);
            header.width = static_cast<unsigned char>(layer->width);
            header.height = static_cast<unsigned char>(layer->height);
            header.minx = static_cast<unsigned char>(layer->minx);
            header.maxx = static_cast<unsigned char>(layer->maxx);
            header.miny = static_cast<unsigned char>(layer->miny);
            header.maxy = static_cast<unsigned char>(layer->maxy);
            header.hmin = static_cast<unsigned short>(layer->hmin);
            header.hmax = static_cast<unsigned short>(layer->hmax);

            unsigned char* data = nullptr;
            int size = 0;
            if (dtStatusFailed(dtBuildTileCacheLayer(&compressor, &header, layer->heights, layer->areas, layer->cons, &data, &size)))
            {
                Fail("Detour could not make a layer of tile %d, %d", tx, tz);
                made = -1;
                break;
            }

            const int32_t length = size;
            const size_t at = out.size();
            out.resize(at + sizeof(length) + static_cast<size_t>(size));
            std::memcpy(&out[at], &length, sizeof(length));
            std::memcpy(&out[at + sizeof(length)], data, static_cast<size_t>(size));
            dtFree(data);
            ++made;
        }
    } while (false);

    rcFreeHeightfieldLayerSet(layers);
    rcFreeCompactHeightfield(compact);
    rcFreeHeightField(solid);
    return made;
}

// A navmesh of a bake's data, its tiles built; null where they are none, saying why.
NavMesh* Load(const unsigned char* data, size_t size)
{
    SetHeader header{};
    if (size < sizeof(header))
    {
        Fail("the data is no navmesh");
        return nullptr;
    }

    std::memcpy(&header, data, sizeof(header));
    if (header.Magic != SetMagic)
    {
        Fail(header.Magic == static_cast<uint32_t>(DT_NAVMESH_MAGIC) ? "the navmesh was baked before navmeshes were cut into tiles: bake it again" : "the data is no navmesh");
        return nullptr;
    }

    if (header.Version != SetVersion)
    {
        Fail("the navmesh was baked by another version of the Navigation package: bake it again");
        return nullptr;
    }

    // Where each layer is, and then the links, which every tile is built with.
    std::vector<std::pair<size_t, int32_t>> spans;
    size_t at = sizeof(header);
    for (int32_t i = 0; i < header.Layers; ++i)
    {
        int32_t length = 0;
        if (at + sizeof(length) > size)
        {
            Fail("the navmesh's data ends before its layer %d", i);
            return nullptr;
        }

        std::memcpy(&length, data + at, sizeof(length));
        at += sizeof(length);
        if (length <= 0 || at + static_cast<size_t>(length) > size)
        {
            Fail("the navmesh's layer %d is cut short", i);
            return nullptr;
        }

        spans.emplace_back(at, length);
        at += static_cast<size_t>(length);
    }

    int32_t link_count = 0;
    if (at + sizeof(link_count) > size)
    {
        Fail("the navmesh's links are cut short");
        return nullptr;
    }

    std::memcpy(&link_count, data + at, sizeof(link_count));
    at += sizeof(link_count);
    if (link_count < 0 || link_count > MaxLinks || at + sizeof(AbyssRecastLink) * static_cast<size_t>(link_count) > size)
    {
        Fail("the navmesh's links are cut short");
        return nullptr;
    }

    auto* navmesh = new NavMesh();
    for (float& cost : navmesh->Costs)
    {
        cost = 1.0f;
    }

    navmesh->Crossings.resize(MaxAgents);
    for (int32_t i = 0; i < link_count; ++i)
    {
        AbyssRecastLink link{};
        std::memcpy(&link, data + at + sizeof(AbyssRecastLink) * static_cast<size_t>(i), sizeof(link));
        Links& joined = navmesh->Joined;
        joined.Ends.insert(joined.Ends.end(), link.Start, link.Start + 3);
        joined.Ends.insert(joined.Ends.end(), link.End, link.End + 3);
        joined.Radii.push_back(link.Radius);
        joined.Areas.push_back(static_cast<unsigned char>(link.Area));
        joined.Flags.push_back(FlagOf(static_cast<unsigned char>(link.Area)));
        joined.Directions.push_back(link.BothWays != 0 ? DT_OFFMESH_CON_BIDIR : 0);
        joined.Ids.push_back(link.Id);
    }

    navmesh->Process.Joined = &navmesh->Joined;
    navmesh->Process.DetailDistance = header.DetailDistance;
    navmesh->Process.DetailError = header.DetailError;
    navmesh->Mesh = dtAllocNavMesh();
    navmesh->Query = dtAllocNavMeshQuery();
    navmesh->Cache = dtAllocTileCache();
    navmesh->Process.Cache = navmesh->Cache;
    dtTileCacheParams cache = header.Cache;
    cache.maxObstacles = MaxObstacles;
    if (dtStatusFailed(navmesh->Mesh->init(&header.Mesh))
        || dtStatusFailed(navmesh->Cache->init(&cache, &navmesh->Alloc, &navmesh->Compressor, &navmesh->Process)))
    {
        Free(navmesh);
        Fail("the navmesh's tiles could not be made room for");
        return nullptr;
    }

    for (size_t i = 0; i < spans.size(); ++i)
    {
        const int32_t length = spans[i].second;
        auto* copy = static_cast<unsigned char*>(dtAlloc(static_cast<size_t>(length), DT_ALLOC_PERM));
        std::memcpy(copy, data + spans[i].first, static_cast<size_t>(length));
        dtCompressedTileRef tile = 0;
        dtStatus added = navmesh->Cache->addTile(copy, length, DT_COMPRESSEDTILE_FREE_DATA, &tile);
        if (dtStatusFailed(added))
        {
            dtFree(copy);
            Free(navmesh);
            Fail(dtStatusDetail(added, DT_WRONG_VERSION) ? "the navmesh was baked by another version of Detour: bake it again" : "the navmesh's layer %d could not be read", static_cast<int>(i));
            return nullptr;
        }

        if (dtStatusFailed(navmesh->Cache->buildNavMeshTile(tile, navmesh->Mesh)))
        {
            Free(navmesh);
            Fail("the navmesh's layer %d could not be built", static_cast<int>(i));
            return nullptr;
        }
    }

    if (dtStatusFailed(navmesh->Query->init(navmesh->Mesh, MaxSearchNodes)))
    {
        Free(navmesh);
        Fail("a navmesh's query could not be made");
        return nullptr;
    }

    Fill(navmesh->Filter, *navmesh, EveryArea);
    navmesh->AgentRadius = header.Cache.walkableRadius;
    return navmesh;
}

int32_t PolygonCount(const dtNavMesh* mesh)
{
    int32_t polygons = 0;
    for (int t = 0; t < mesh->getMaxTiles(); ++t)
    {
        const dtMeshTile* tile = mesh->getTile(t);
        if (tile != nullptr && tile->header != nullptr)
        {
            polygons += tile->header->polyCount;
        }
    }

    return polygons;
}

// The crowd of a navmesh's agents, made as the first is added, with the four qualities of avoidance
// Recast's demo sets up (RecastDemo/Source/CrowdTool.cpp, CrowdToolState::init); null where it could
// not be made.
dtCrowd* CrowdOf(NavMesh* navmesh)
{
    if (navmesh->Crowd != nullptr)
    {
        return navmesh->Crowd;
    }

    dtCrowd* crowd = dtAllocCrowd();
    if (crowd == nullptr || !crowd->init(MaxAgents, dtMax(navmesh->AgentRadius * 2.0f, 1.0f), navmesh->Mesh))
    {
        dtFreeCrowd(crowd);
        Fail("a navmesh's crowd could not be made");
        return nullptr;
    }

    dtObstacleAvoidanceParams avoidance;
    std::memcpy(&avoidance, crowd->getObstacleAvoidanceParams(0), sizeof(avoidance));
    avoidance.velBias = 0.5f;
    const unsigned char qualities[4][3] = {{5, 2, 1}, {5, 2, 2}, {7, 2, 3}, {7, 3, 3}};
    for (int i = 0; i < 4; ++i)
    {
        avoidance.adaptiveDivs = qualities[i][0];
        avoidance.adaptiveRings = qualities[i][1];
        avoidance.adaptiveDepth = qualities[i][2];
        crowd->setObstacleAvoidanceParams(i, &avoidance);
    }

    navmesh->Masks[0] = EveryArea;
    navmesh->MaskCount = 1;
    Fill(*crowd->getEditableFilter(0), *navmesh, EveryArea);
    navmesh->Crowd = crowd;
    return crowd;
}

} // namespace

// How a navmesh is baked: the agent it is for and how finely the scene is sampled; see
// abyss_recast_bake. Laid out as the package's C# declares it.
struct AbyssRecastBake
{
    float CellSize;            // How wide a cell of the scene is sampled, in meters.
    float CellHeight;          // How tall, in meters.
    float AgentHeight;         // How tall the agent is: the room it needs above the floor.
    float AgentRadius;         // How far from a wall it keeps.
    float AgentClimb;          // The tallest step it walks up.
    float AgentSlope;          // The steepest slope it walks, in degrees.
    float RegionMinSize;       // The smallest island kept, in cells across.
    float RegionMergeSize;     // Regions smaller than this, in cells across, joined to their neighbors.
    float EdgeMaxLength;       // The longest edge of a polygon along a wall, in meters; 0 for any.
    float EdgeMaxError;        // How far an edge may stray from the wall it follows, in cells.
    float DetailSampleDistance; // How far apart heights are sampled across a polygon, in cells; below 1 for none.
    float DetailSampleMaxError; // How far the detail may stray from the floor, in cell heights.
    int32_t VerticesPerPolygon; // The most corners a polygon has, 3 to 6.
    int32_t Partition;          // How the floor is split into regions: 0 watershed, 1 monotone, 2 layers.
};

// How an agent walks, as the package's C# declares it.
struct AbyssRecastAgent
{
    float Radius;           // How far from a wall and from others it keeps, in meters.
    float Height;           // How tall it is, in meters.
    float MaxSpeed;         // How fast it walks, in meters a second; 0 for one that never moves of itself.
    float MaxAcceleration;  // How fast it gets to that speed and stops, in meters a second a second.
    float SeparationWeight; // How hard it keeps clear of others nearby.
    int32_t Avoidance;      // How well it steers around others: 0 not at all, 1 to 4 from the least to the best.
    int32_t Areas;          // The areas it walks, a polygon's flags; the low 16 bits.
};

// What an agent is doing, for the package's C# to read after an update.
struct AbyssRecastAgentState
{
    float Position[3];       // Where it is, on the navmesh.
    float Velocity[3];       // How it is moving, in meters a second.
    float NextCorner[3];     // The corner of its path it is heading for; where it is with none.
    float RemainingDistance; // How far it is along its path to the end of it; 0 with none.
    int32_t OnNavMesh;       // 1 where it is on the navmesh, 0 where it was put where none is.
    int32_t Moving;          // 1 while it has somewhere to go: a point or a velocity.
    int32_t PathPending;     // 1 while its path is being searched for.
    int32_t Partial;         // 1 where its path ends short of where it was sent, nearest to it.
    int32_t Link;            // The link the crowd moves it across, by its id; -1 for none.
    float LinkStart[3];      // The end of that link it crosses from, on the navmesh.
    float LinkEnd[3];        // And the one it crosses to.
};

// What went wrong in the last call that failed on this thread, written into `out` (up to `capacity`
// bytes with its ending zero); how long it is.
ABYSS_RECAST_API int32_t abyss_recast_error(char* out, int32_t capacity)
{
    const int32_t length = static_cast<int32_t>(t_error.size());
    if (out != nullptr && capacity > 0)
    {
        const int32_t written = length < capacity - 1 ? length : capacity - 1;
        std::memcpy(out, t_error.data(), static_cast<size_t>(written));
        out[written] = 0;
    }

    return length;
}

// Recast's version, as released: what a bake was made with.
ABYSS_RECAST_API const char* abyss_recast_version()
{
    return "1.6.0";
}

// Bakes a navmesh from triangles: `vertices` three floats a corner, `triangles` three corners a
// triangle, every one a floor where it is flat enough and an obstacle where it is not; `areas` the
// area of each floor, a byte a triangle (0 for Not Walkable, an obstacle however flat), or null for
// Walkable every one; `volumes` boxes making the floor in them an area, later ones over earlier;
// and `links` the ways across that the navmesh keeps. The navmesh's data — its tiles' layers of floor,
// which abyss_recast_load builds and obstacles cut into, and its links — is put in `*out_data`
// (freed with abyss_recast_free) and its length in `*out_size`. Returns 1, or 0 where nothing walkable
// was found or the bake failed, saying why.
ABYSS_RECAST_API int32_t abyss_recast_bake(
    const float* vertices,
    int32_t vertex_count,
    const int32_t* triangles,
    int32_t triangle_count,
    const unsigned char* areas,
    const AbyssRecastVolume* volumes,
    int32_t volume_count,
    const AbyssRecastLink* links,
    int32_t link_count,
    const AbyssRecastBake* settings,
    unsigned char** out_data,
    int32_t* out_size)
{
    if (vertices == nullptr || triangles == nullptr || settings == nullptr || out_data == nullptr || out_size == nullptr
        || (volume_count > 0 && volumes == nullptr) || (link_count > 0 && links == nullptr))
    {
        Fail("a bake was given nothing to bake from");
        return 0;
    }

    if (volume_count < 0 || link_count < 0 || link_count > MaxLinks)
    {
        Fail("a bake holds %d links at most", MaxLinks);
        return 0;
    }

    for (int32_t i = 0; areas != nullptr && i < triangle_count; ++i)
    {
        if (areas[i] >= MaxAreas)
        {
            Fail("triangle %d's area is %d, and an area is 0 to %d", i, areas[i], MaxAreas - 1);
            return 0;
        }
    }

    for (int32_t i = 0; i < volume_count; ++i)
    {
        const AbyssRecastVolume& volume = volumes[i];
        if (volume.PointCount < 3 || volume.PointCount > 8 || volume.Area < 0 || volume.Area >= MaxAreas
            || !Finite(volume.Points, volume.PointCount * 3) || !std::isfinite(volume.MinY) || !std::isfinite(volume.MaxY))
        {
            Fail("volume %d is no box of floor: 3 to 8 corners, finite, and an area 0 to %d", i, MaxAreas - 1);
            return 0;
        }
    }

    for (int32_t i = 0; i < link_count; ++i)
    {
        const AbyssRecastLink& link = links[i];
        if (!Finite(link.Start, 3) || !Finite(link.End, 3) || !(link.Radius > 0.0f) || link.Area < 1 || link.Area >= MaxAreas)
        {
            Fail("link %d is no way across: finite ends, a radius above 0, and an area 1 to %d", i, MaxAreas - 1);
            return 0;
        }
    }

    *out_data = nullptr;
    *out_size = 0;
    if (vertex_count <= 0 || triangle_count <= 0)
    {
        Fail("there is nothing to bake: no triangles");
        return 0;
    }

    if (!Finite(vertices, vertex_count * 3))
    {
        Fail("a corner of the scene's triangles is no number");
        return 0;
    }

    for (int32_t i = 0; i < triangle_count * 3; ++i)
    {
        if (triangles[i] < 0 || triangles[i] >= vertex_count)
        {
            Fail("triangle %d names corner %d of %d", i / 3, triangles[i], vertex_count);
            return 0;
        }
    }

    const AbyssRecastBake& s = *settings;
    if (!(s.CellSize > 0.0f) || !(s.CellHeight > 0.0f) || !(s.AgentHeight > 0.0f) || s.AgentRadius < 0.0f
        || s.AgentClimb < 0.0f || s.VerticesPerPolygon < 3 || s.VerticesPerPolygon > DT_VERTS_PER_POLYGON)
    {
        Fail("the bake's sizes cannot make a navmesh: cells and the agent's height above nothing, and 3 to %d corners a polygon", DT_VERTS_PER_POLYGON);
        return 0;
    }

    rcConfig config{};
    config.cs = s.CellSize;
    config.ch = s.CellHeight;
    config.walkableSlopeAngle = s.AgentSlope;
    config.walkableHeight = static_cast<int>(std::ceil(s.AgentHeight / config.ch));
    config.walkableClimb = static_cast<int>(std::floor(s.AgentClimb / config.ch));
    config.walkableRadius = static_cast<int>(std::ceil(s.AgentRadius / config.cs));
    config.maxEdgeLen = static_cast<int>(s.EdgeMaxLength / config.cs);
    config.maxSimplificationError = s.EdgeMaxError;
    config.minRegionArea = static_cast<int>(rcSqr(s.RegionMinSize));
    config.mergeRegionArea = static_cast<int>(rcSqr(s.RegionMergeSize));
    config.maxVertsPerPoly = s.VerticesPerPolygon;
    config.tileSize = TileCells;
    config.borderSize = config.walkableRadius + 3;
    config.width = config.tileSize + config.borderSize * 2;
    config.height = config.tileSize + config.borderSize * 2;
    config.detailSampleDist = s.DetailSampleDistance < 0.9f ? 0.0f : config.cs * s.DetailSampleDistance;
    config.detailSampleMaxError = config.ch * s.DetailSampleMaxError;
    rcCalcBounds(vertices, vertex_count, config.bmin, config.bmax);

    // Seen from above, a scene of walls alone covers no ground at all.
    int cells_x = 0;
    int cells_z = 0;
    rcCalcGridSize(config.bmin, config.bmax, config.cs, &cells_x, &cells_z);
    if (cells_x <= 0 || cells_z <= 0)
    {
        Fail("nothing in the scene is walkable: seen from above, its triangles cover %.2f by %.2f meters", config.bmax[0] - config.bmin[0], config.bmax[2] - config.bmin[2]);
        return 0;
    }

    // A navmesh numbers its tiles in 14 bits at most, leaving the rest of a polygon's number for its
    // polygons and their reuse.
    const int tiles_x = (cells_x + TileCells - 1) / TileCells;
    const int tiles_z = (cells_z + TileCells - 1) / TileCells;
    if (static_cast<int64_t>(tiles_x) * tiles_z * ExpectedLayersPerTile > (1 << 14))
    {
        Fail("the scene is %.0f by %.0f meters, %d by %d tiles of %.1f meters, more than a navmesh holds: bake it with larger cells", config.bmax[0] - config.bmin[0], config.bmax[2] - config.bmin[2], tiles_x, tiles_z, TileCells * config.cs);
        return 0;
    }

    SetHeader header{};
    header.Magic = SetMagic;
    header.Version = SetVersion;
    dtVcopy(header.Mesh.orig, config.bmin);
    header.Mesh.tileWidth = TileCells * config.cs;
    header.Mesh.tileHeight = TileCells * config.cs;
    dtVcopy(header.Cache.orig, config.bmin);
    header.Cache.cs = config.cs;
    header.Cache.ch = config.ch;
    header.Cache.width = TileCells;
    header.Cache.height = TileCells;
    header.Cache.walkableHeight = s.AgentHeight;
    header.Cache.walkableRadius = s.AgentRadius;
    header.Cache.walkableClimb = s.AgentClimb;
    header.Cache.maxSimplificationError = s.EdgeMaxError;
    header.Cache.maxObstacles = MaxObstacles;
    header.DetailDistance = config.detailSampleDist;
    header.DetailError = config.detailSampleMaxError;

    t_error.clear();
    Context context;
    std::vector<unsigned char> set(sizeof(header));
    const float tile_size = TileCells * config.cs;
    std::vector<std::vector<int>> buckets = Buckets(vertices, triangles, triangle_count, config.bmin, tile_size, static_cast<float>(config.borderSize) * config.cs, tiles_x, tiles_z);
    const Scene scene{vertices, vertex_count, triangles, areas, volumes, volume_count};
    int32_t layers = 0;
    for (int z = 0; z < tiles_z; ++z)
    {
        for (int x = 0; x < tiles_x; ++x)
        {
            const std::vector<int>& bucket = buckets[static_cast<size_t>(z) * static_cast<size_t>(tiles_x) + static_cast<size_t>(x)];
            if (bucket.empty())
            {
                continue;
            }

            const int made = RasterizeTile(context, config, x, z, scene, bucket, set);
            if (made < 0)
            {
                if (t_error.empty())
                {
                    Fail("tile %d, %d of the bake failed", x, z);
                }

                return 0;
            }

            layers += made;
        }
    }

    // Room for every layer made, each a tile of the navmesh, and as many as a scene this size has on
    // average.
    const int capacity = dtMax(layers, tiles_x * tiles_z * ExpectedLayersPerTile);
    if (capacity > (1 << 14))
    {
        Fail("the scene has %d layers of floor, more than a navmesh holds (%d): bake it with larger cells", layers, 1 << 14);
        return 0;
    }

    const int tile_bits = static_cast<int>(dtIlog2(dtNextPow2(static_cast<unsigned int>(capacity))));
    header.Mesh.maxTiles = 1 << tile_bits;
    header.Mesh.maxPolys = 1 << (22 - tile_bits);
    header.Cache.maxTiles = capacity;
    header.Layers = layers;
    std::memcpy(set.data(), &header, sizeof(header));
    const size_t joined = set.size();
    set.resize(joined + sizeof(link_count) + sizeof(AbyssRecastLink) * static_cast<size_t>(link_count));
    std::memcpy(&set[joined], &link_count, sizeof(link_count));
    if (link_count > 0)
    {
        std::memcpy(&set[joined + sizeof(link_count)], links, sizeof(AbyssRecastLink) * static_cast<size_t>(link_count));
    }

    // Built once here, so a bake of nothing an agent walks says so rather than loading as none.
    NavMesh* built = layers > 0 ? Load(set.data(), set.size()) : nullptr;
    const int32_t polygons = built != nullptr ? PolygonCount(built->Mesh) : 0;
    if (built != nullptr)
    {
        Free(built);
    }

    if (polygons == 0)
    {
        Fail("nothing in the scene is walkable for this agent: floors flatter than %.0f degrees with %.2f meters above them", s.AgentSlope, s.AgentHeight);
        return 0;
    }

    auto* data = static_cast<unsigned char*>(dtAlloc(set.size(), DT_ALLOC_PERM));
    std::memcpy(data, set.data(), set.size());
    *out_data = data;
    *out_size = static_cast<int32_t>(set.size());
    return 1;
}

// Frees what abyss_recast_bake made.
ABYSS_RECAST_API void abyss_recast_free(unsigned char* data)
{
    dtFree(data);
}

// A navmesh made of `size` bytes of `data` a bake made, its tiles built, with a query on it; null
// where they are no navmesh, saying why. Destroyed with abyss_recast_destroy.
ABYSS_RECAST_API void* abyss_recast_load(const unsigned char* data, int32_t size)
{
    if (data == nullptr || size <= 0)
    {
        Fail("a navmesh was loaded from nothing");
        return nullptr;
    }

    return Load(data, static_cast<size_t>(size));
}

// Destroys what abyss_recast_load made, its crowd and its obstacles with it; null is nothing.
ABYSS_RECAST_API void abyss_recast_destroy(void* navmesh)
{
    if (navmesh != nullptr)
    {
        Free(static_cast<NavMesh*>(navmesh));
    }
}

// The point of the navmesh closest to `point`, searched for within `extents` of it each way, into
// `out_point`. Returns 1, or 0 where none is that close.
ABYSS_RECAST_API int32_t abyss_recast_closest_point(void* navmesh, const float* point, const float* extents, float* out_point)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || point == nullptr || extents == nullptr || out_point == nullptr)
    {
        Fail("a closest point was asked of nothing");
        return 0;
    }

    dtPolyRef polygon = 0;
    held->Query->findNearestPoly(point, extents, &held->Filter, &polygon, out_point);
    return polygon != 0 ? 1 : 0;
}

// The corners of a path from `start` to `end` along the navmesh, each end first moved to the closest
// point of it within `extents`: up to `max_corners`, three floats each, into `out_corners`, the start
// first and the end last. `*out_partial` is 1 where the end could not be reached and the path ends
// where it gets closest; it crosses only the areas `areas` flags, at their costs. Returns how many
// corners, or -1 where either end is not that close to it.
ABYSS_RECAST_API int32_t abyss_recast_find_path(
    void* navmesh,
    const float* start,
    const float* end,
    const float* extents,
    int32_t areas,
    float* out_corners,
    int32_t max_corners,
    int32_t* out_partial)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || start == nullptr || end == nullptr || extents == nullptr || out_corners == nullptr || out_partial == nullptr || max_corners < 2)
    {
        Fail("a path was asked of nothing, or with room for fewer than two corners");
        return -1;
    }

    *out_partial = 0;
    dtQueryFilter filter;
    Fill(filter, *held, static_cast<unsigned short>(areas));
    dtPolyRef from = 0;
    dtPolyRef to = 0;
    float first[3];
    float last[3];
    held->Query->findNearestPoly(start, extents, &filter, &from, first);
    held->Query->findNearestPoly(end, extents, &filter, &to, last);
    if (from == 0 || to == 0)
    {
        Fail(from == 0 ? "the path's start is not on the navmesh" : "the path's end is not on the navmesh");
        return -1;
    }

    dtPolyRef path[MaxPathPolygons];
    int count = 0;
    dtStatus found = held->Query->findPath(from, to, first, last, &filter, path, &count, MaxPathPolygons);
    if (dtStatusFailed(found) || count == 0)
    {
        Fail("no path could be searched for");
        return -1;
    }

    // Short of the end, it ends at the point of the last polygon reached closest to it.
    float goal[3];
    dtVcopy(goal, last);
    if (path[count - 1] != to || dtStatusDetail(found, DT_PARTIAL_RESULT))
    {
        *out_partial = 1;
        held->Query->closestPointOnPoly(path[count - 1], last, goal, nullptr);
    }

    int corners = 0;
    held->Query->findStraightPath(first, goal, path, count, out_corners, nullptr, nullptr, &corners, max_corners);
    return corners;
}

// Casts a ray along the navmesh from `start`, moved to the closest point of it within `extents`,
// toward `end`, as an agent walking straight would. Returns 1 where a wall stops it short, with where
// in `out_hit` and how far along, 0 to 1, in `*out_t`; 0 where it reaches the end; -1 where the start
// is not on the navmesh.
ABYSS_RECAST_API int32_t abyss_recast_raycast(void* navmesh, const float* start, const float* end, const float* extents, float* out_hit, float* out_t)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || start == nullptr || end == nullptr || extents == nullptr || out_hit == nullptr || out_t == nullptr)
    {
        Fail("a ray was cast on nothing");
        return -1;
    }

    dtPolyRef from = 0;
    float first[3];
    held->Query->findNearestPoly(start, extents, &held->Filter, &from, first);
    if (from == 0)
    {
        Fail("the ray's start is not on the navmesh");
        return -1;
    }

    float t = 0.0f;
    float normal[3];
    dtPolyRef visited[MaxPathPolygons];
    int count = 0;
    held->Query->raycast(from, first, end, &held->Filter, &t, normal, visited, &count, MaxPathPolygons);
    if (t == FLT_MAX)
    {
        dtVcopy(out_hit, end);
        *out_t = 1.0f;
        return 0;
    }

    dtVlerp(out_hit, first, end, t);
    if (count > 0)
    {
        float height = 0.0f;
        if (dtStatusSucceed(held->Query->getPolyHeight(visited[count - 1], out_hit, &height)))
        {
            out_hit[1] = height;
        }
    }

    *out_t = t;
    return 1;
}

// The navmesh's triangles, to draw: three corners a triangle, three floats a corner, up to
// `max_corners` into `out_positions` (which may be null to count them), and each triangle's area, a
// byte, into `out_areas` where it is not null. Returns how many corners there are in all.
ABYSS_RECAST_API int32_t abyss_recast_triangles(void* navmesh, float* out_positions, unsigned char* out_areas, int32_t max_corners)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr)
    {
        return 0;
    }

    int32_t corners = 0;
    const dtNavMesh* mesh = held->Mesh;
    for (int t = 0; t < mesh->getMaxTiles(); ++t)
    {
        const dtMeshTile* tile = mesh->getTile(t);
        if (tile == nullptr || tile->header == nullptr)
        {
            continue;
        }

        for (int p = 0; p < tile->header->polyCount; ++p)
        {
            const dtPoly* polygon = &tile->polys[p];
            if (polygon->getType() == DT_POLYTYPE_OFFMESH_CONNECTION)
            {
                continue;
            }

            const dtPolyDetail* detail = &tile->detailMeshes[p];
            for (int j = 0; j < detail->triCount; ++j)
            {
                const unsigned char* triangle = &tile->detailTris[(detail->triBase + static_cast<unsigned int>(j)) * 4];
                if (out_areas != nullptr && corners + 2 < max_corners)
                {
                    out_areas[corners / 3] = polygon->getArea();
                }

                for (int k = 0; k < 3; ++k)
                {
                    if (out_positions != nullptr && corners < max_corners)
                    {
                        dtVcopy(&out_positions[corners * 3], DetailCorner(tile, polygon, detail, triangle[k]));
                    }

                    ++corners;
                }
            }
        }
    }

    return corners;
}

// The navmesh's polygons' edges, to draw: two corners an edge, three floats a corner, up to
// `max_corners` into `out_positions` (which may be null to count them) — its outline where `outline`
// is 1, an edge no neighbor shares, and the edges between its polygons, each once, where it is 0; an
// edge between two tiles is between two polygons, drawn from the tile numbered lower.
// Returns how many corners there are in all.
ABYSS_RECAST_API int32_t abyss_recast_edges(void* navmesh, int32_t outline, float* out_positions, int32_t max_corners)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr)
    {
        return 0;
    }

    int32_t corners = 0;
    const dtNavMesh* mesh = held->Mesh;
    for (int t = 0; t < mesh->getMaxTiles(); ++t)
    {
        const dtMeshTile* tile = mesh->getTile(t);
        if (tile == nullptr || tile->header == nullptr)
        {
            continue;
        }

        for (int p = 0; p < tile->header->polyCount; ++p)
        {
            const dtPoly* polygon = &tile->polys[p];
            if (polygon->getType() == DT_POLYTYPE_OFFMESH_CONNECTION)
            {
                continue;
            }

            for (int j = 0; j < polygon->vertCount; ++j)
            {
                const unsigned short neighbor = polygon->neis[j];
                bool shared = neighbor != 0 && (neighbor & DT_EXT_LINK) == 0;
                bool drawn_here = shared && neighbor - 1 > p;

                // An edge on the tile's side is shared where it is linked to the tile beside it.
                if ((neighbor & DT_EXT_LINK) != 0)
                {
                    for (unsigned int k = polygon->firstLink; k != DT_NULL_LINK; k = tile->links[k].next)
                    {
                        if (tile->links[k].edge == j)
                        {
                            shared = true;
                            drawn_here = static_cast<int>(mesh->decodePolyIdTile(tile->links[k].ref)) > t;
                            break;
                        }
                    }
                }

                if ((outline != 0) == shared || (shared && !drawn_here))
                {
                    continue;
                }

                const float* a = &tile->verts[polygon->verts[j] * 3];
                const float* b = &tile->verts[polygon->verts[(j + 1) % polygon->vertCount] * 3];
                if (out_positions != nullptr && corners + 1 < max_corners)
                {
                    dtVcopy(&out_positions[corners * 3], a);
                    dtVcopy(&out_positions[(corners + 1) * 3], b);
                }

                corners += 2;
            }
        }
    }

    return corners;
}

// How many polygons the navmesh has, and its bounds into `out_min` and `out_max`.
ABYSS_RECAST_API int32_t abyss_recast_polygons(void* navmesh, float* out_min, float* out_max)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr)
    {
        return 0;
    }

    float low[3] = {FLT_MAX, FLT_MAX, FLT_MAX};
    float high[3] = {-FLT_MAX, -FLT_MAX, -FLT_MAX};
    const dtNavMesh* mesh = held->Mesh;
    for (int t = 0; t < mesh->getMaxTiles(); ++t)
    {
        const dtMeshTile* tile = mesh->getTile(t);
        if (tile != nullptr && tile->header != nullptr && tile->header->polyCount > 0)
        {
            dtVmin(low, tile->header->bmin);
            dtVmax(high, tile->header->bmax);
        }
    }

    if (out_min != nullptr && out_max != nullptr)
    {
        dtVcopy(out_min, low);
        dtVcopy(out_max, high);
    }

    return PolygonCount(mesh);
}

// Moves the navmesh on by `seconds`: the tiles an obstacle cut into or left built again, as many as
// Detour's tile cache builds at once, then each agent of its crowd moved. Returns 1 where its tiles
// were being built again, so what draws it draws it again.
ABYSS_RECAST_API int32_t abyss_recast_update(void* navmesh, float seconds)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr)
    {
        return 0;
    }

    int32_t changed = 0;
    if (held->Changing)
    {
        bool up_to_date = true;
        held->Cache->update(seconds, held->Mesh, &up_to_date);
        held->Changing = !up_to_date;
        changed = 1;
    }

    dtCrowd* crowd = held->Crowd;
    if (crowd != nullptr && seconds > 0.0f)
    {
        crowd->update(seconds, nullptr);

        // An agent the crowd started across a link in this update: which link, from which end to which,
        // kept for the package, which moves it across itself (abyss_recast_agent_hold); the crowd's own
        // straight hop stopped, and the agent put back where it was as the update began.
        for (int i = 0; i < crowd->getAgentCount(); ++i)
        {
            dtCrowdAgent* agent = crowd->getEditableAgent(i);
            dtCrowdAgentAnimation& hop = CrossingOf(crowd, i);
            if (!agent->active || agent->state != DT_CROWDAGENT_STATE_OFFMESH || !hop.active)
            {
                continue;
            }

            Crossing& crossing = held->Crossings[static_cast<size_t>(i)];
            const dtOffMeshConnection* link = held->Mesh->getOffMeshConnectionByRef(hop.polyRef);
            crossing.Link = link != nullptr ? static_cast<int32_t>(link->userId) : 0;
            dtVcopy(crossing.Start, hop.startPos);
            dtVcopy(crossing.End, hop.endPos);
            dtVcopy(agent->npos, hop.initPos);
            hop.active = false;
        }
    }

    return changed;
}

// Has a meter of each area cost `costs[area]` to walk from now on, for the first `count` areas, in every
// path the navmesh finds and every agent of its crowd walks: 1 for Walkable's, more for a floor walked
// only where going around is longer, less for one preferred.
ABYSS_RECAST_API void abyss_recast_costs(void* navmesh, const float* costs, int32_t count)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || costs == nullptr)
    {
        return;
    }

    for (int32_t i = 0; i < dtMin(count, static_cast<int32_t>(MaxAreas)); ++i)
    {
        if (std::isfinite(costs[i]) && costs[i] > 0.0f)
        {
            held->Costs[i] = costs[i];
        }
    }

    Fill(held->Filter, *held, EveryArea);
    for (int i = 0; held->Crowd != nullptr && i < held->MaskCount; ++i)
    {
        Fill(*held->Crowd->getEditableFilter(i), *held, held->Masks[i]);
    }
}

// Cuts an obstacle into the navmesh: an upright cylinder where `cylinder` is 1, `half_extents` its
// radius and half its height, or a box `half_extents` each way from its middle turned `yaw` radians
// about the up axis — grown by the agent's radius each way across, as the bake keeps the agent that
// far off a wall, and the tiles it covers built again by abyss_recast_update. Returns the obstacle's
// number, or 0 where it could not be cut in, saying why.
ABYSS_RECAST_API uint32_t abyss_recast_obstacle_add(void* navmesh, int32_t cylinder, const float* center, const float* half_extents, float yaw)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || center == nullptr || half_extents == nullptr)
    {
        Fail("an obstacle was cut into nothing");
        return 0;
    }

    dtObstacleRef obstacle = 0;
    dtStatus cut;
    if (cylinder != 0)
    {
        const float bottom[3] = {center[0], center[1] - half_extents[1], center[2]};
        cut = held->Cache->addObstacle(bottom, half_extents[0] + held->AgentRadius, half_extents[1] * 2.0f, &obstacle);
    }
    else
    {
        const float grown[3] = {half_extents[0] + held->AgentRadius, half_extents[1], half_extents[2] + held->AgentRadius};
        cut = held->Cache->addBoxObstacle(center, grown, yaw, &obstacle);
    }

    if (dtStatusFailed(cut))
    {
        Fail(dtStatusDetail(cut, DT_BUFFER_TOO_SMALL) ? "too many obstacles were cut in or taken out at once" : "a navmesh holds %d obstacles at most", MaxObstacles);
        return 0;
    }

    held->Changing = true;
    return obstacle;
}

// Takes obstacle `obstacle` out of the navmesh, its tiles built again by abyss_recast_update.
// Returns 1, or 0 where it could not be, saying why.
ABYSS_RECAST_API int32_t abyss_recast_obstacle_remove(void* navmesh, uint32_t obstacle)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr)
    {
        return 0;
    }

    if (dtStatusFailed(held->Cache->removeObstacle(obstacle)))
    {
        Fail("too many obstacles were cut in or taken out at once");
        return 0;
    }

    held->Changing = true;
    return 1;
}

// An agent put on the navmesh where it is closest to `position`, walking as `params` say. Returns
// its number, or -1 where the crowd has no room, saying why.
ABYSS_RECAST_API int32_t abyss_recast_agent_add(void* navmesh, const float* position, const AbyssRecastAgent* params)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || position == nullptr || params == nullptr)
    {
        Fail("an agent was put on nothing");
        return -1;
    }

    dtCrowd* crowd = CrowdOf(held);
    if (crowd == nullptr)
    {
        return -1;
    }

    dtCrowdAgentParams walks{};
    walks.radius = params->Radius;
    walks.height = params->Height;
    walks.maxSpeed = params->MaxSpeed;
    walks.maxAcceleration = params->MaxAcceleration;
    walks.collisionQueryRange = params->Radius * 12.0f;
    walks.pathOptimizationRange = params->Radius * 30.0f;
    walks.separationWeight = params->SeparationWeight;
    walks.updateFlags = params->MaxSpeed > 0.0f ? DT_CROWD_ANTICIPATE_TURNS | DT_CROWD_OPTIMIZE_VIS | DT_CROWD_OPTIMIZE_TOPO : 0;
    if (params->Avoidance > 0 && params->MaxSpeed > 0.0f)
    {
        walks.updateFlags |= DT_CROWD_OBSTACLE_AVOIDANCE | DT_CROWD_SEPARATION;
        walks.obstacleAvoidanceType = static_cast<unsigned char>(dtClamp(params->Avoidance, 1, 4) - 1);
    }

    walks.queryFilterType = FilterFor(*held, static_cast<unsigned short>(params->Areas));

    const int agent = crowd->addAgent(position, &walks);
    if (agent < 0)
    {
        Fail("a navmesh's crowd holds %d agents at most", MaxAgents);
    }
    else
    {
        CrossingOf(crowd, agent).active = false;
        held->Crossings[static_cast<size_t>(agent)] = Crossing{};
    }

    return agent;
}

// Takes agent `agent` off the navmesh.
ABYSS_RECAST_API void abyss_recast_agent_remove(void* navmesh, int32_t agent)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held != nullptr && held->Crowd != nullptr && agent >= 0 && agent < held->Crowd->getAgentCount())
    {
        CrossingOf(held->Crowd, agent).active = false;
        held->Crossings[static_cast<size_t>(agent)] = Crossing{};
        held->Crowd->removeAgent(agent);
    }
}

// Has agent `agent` walk as `params` say from now on.
ABYSS_RECAST_API void abyss_recast_agent_set(void* navmesh, int32_t agent, const AbyssRecastAgent* params)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || held->Crowd == nullptr || params == nullptr)
    {
        return;
    }

    const dtCrowdAgent* walking = held->Crowd->getAgent(agent);
    if (walking == nullptr || !walking->active)
    {
        return;
    }

    dtCrowdAgentParams walks = walking->params;
    walks.radius = params->Radius;
    walks.height = params->Height;
    walks.maxSpeed = params->MaxSpeed;
    walks.maxAcceleration = params->MaxAcceleration;
    walks.collisionQueryRange = params->Radius * 12.0f;
    walks.pathOptimizationRange = params->Radius * 30.0f;
    walks.separationWeight = params->SeparationWeight;
    walks.updateFlags = params->MaxSpeed > 0.0f ? DT_CROWD_ANTICIPATE_TURNS | DT_CROWD_OPTIMIZE_VIS | DT_CROWD_OPTIMIZE_TOPO : 0;
    if (params->Avoidance > 0 && params->MaxSpeed > 0.0f)
    {
        walks.updateFlags |= DT_CROWD_OBSTACLE_AVOIDANCE | DT_CROWD_SEPARATION;
        walks.obstacleAvoidanceType = static_cast<unsigned char>(dtClamp(params->Avoidance, 1, 4) - 1);
    }

    walks.queryFilterType = FilterFor(*held, static_cast<unsigned short>(params->Areas));

    held->Crowd->updateAgentParameters(agent, &walks);
}

// Sends agent `agent` to the point of the navmesh closest to `target` within `extents`, of the areas
// it walks; its path is searched for as the crowd moves on. Returns 1, or 0 where no point of the
// navmesh is that close.
ABYSS_RECAST_API int32_t abyss_recast_agent_move(void* navmesh, int32_t agent, const float* target, const float* extents)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || held->Crowd == nullptr || target == nullptr || extents == nullptr)
    {
        return 0;
    }

    const dtCrowdAgent* walking = held->Crowd->getAgent(agent);
    if (walking == nullptr || !walking->active)
    {
        return 0;
    }

    dtPolyRef polygon = 0;
    float nearest[3];
    held->Query->findNearestPoly(target, extents, held->Crowd->getFilter(walking->params.queryFilterType), &polygon, nearest);
    return polygon != 0 && held->Crowd->requestMoveTarget(agent, polygon, nearest) ? 1 : 0;
}

// Has agent `agent` walk at `velocity` rather than to a point, steering as it walks.
ABYSS_RECAST_API void abyss_recast_agent_velocity(void* navmesh, int32_t agent, const float* velocity)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held != nullptr && held->Crowd != nullptr && velocity != nullptr)
    {
        held->Crowd->requestMoveVelocity(agent, velocity);
    }
}

// Stops agent `agent` where it is: nowhere to go, slowing as fast as it may.
ABYSS_RECAST_API void abyss_recast_agent_stop(void* navmesh, int32_t agent)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held != nullptr && held->Crowd != nullptr)
    {
        held->Crowd->resetMoveTarget(agent);
    }
}

// Has agent `agent` be where something else moved it, `position`: along its path where that is near
// where it was, its path kept, or put there afresh where it is not, sent again where it was sent; an
// agent crossing a link put down on the navmesh again.
// Returns 1, or 0 where no point of the navmesh is within `extents` of it.
ABYSS_RECAST_API int32_t abyss_recast_agent_place(void* navmesh, int32_t agent, const float* position, const float* extents)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || held->Crowd == nullptr || position == nullptr || extents == nullptr)
    {
        return 0;
    }

    dtCrowdAgent* walking = held->Crowd->getEditableAgent(agent);
    if (walking == nullptr || !walking->active)
    {
        return 0;
    }

    dtNavMeshQuery* query = held->Query;
    const dtQueryFilter* filter = held->Crowd->getFilter(walking->params.queryFilterType);
    if (walking->state == DT_CROWDAGENT_STATE_WALKING && dtVdist2DSqr(walking->npos, position) < 1.0f)
    {
        walking->corridor.movePosition(position, query, filter);
        dtVcopy(walking->npos, walking->corridor.getPos());
        return 1;
    }

    dtPolyRef polygon = 0;
    float nearest[3];
    query->findNearestPoly(position, extents, filter, &polygon, nearest);
    if (polygon == 0)
    {
        return 0;
    }

    held->Crossings[static_cast<size_t>(agent)] = Crossing{};
    walking->corridor.reset(polygon, nearest);
    walking->boundary.reset();
    walking->state = DT_CROWDAGENT_STATE_WALKING;
    walking->topologyOptTime = 0.0f;
    dtVcopy(walking->npos, nearest);
    dtVset(walking->vel, 0.0f, 0.0f, 0.0f);
    dtVset(walking->dvel, 0.0f, 0.0f, 0.0f);
    walking->ncorners = 0;
    if (walking->targetState != DT_CROWDAGENT_TARGET_NONE && walking->targetState != DT_CROWDAGENT_TARGET_VELOCITY && walking->targetRef != 0)
    {
        held->Crowd->requestMoveTarget(agent, walking->targetRef, walking->targetPos);
    }

    return 1;
}

// Has agent `agent`, crossing a link, be at `position`, moving at `velocity`, as the package moves it
// over: where the others steer around it. It stays off the navmesh until abyss_recast_agent_place puts
// it down on the far side.
ABYSS_RECAST_API void abyss_recast_agent_hold(void* navmesh, int32_t agent, const float* position, const float* velocity)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || held->Crowd == nullptr || position == nullptr || velocity == nullptr)
    {
        return;
    }

    dtCrowdAgent* crossing = held->Crowd->getEditableAgent(agent);
    if (crossing != nullptr && crossing->active && crossing->state == DT_CROWDAGENT_STATE_OFFMESH)
    {
        dtVcopy(crossing->npos, position);
        dtVcopy(crossing->vel, velocity);
    }
}

// The corners of the path agent `agent` walks from where it is to its end, up to `max_corners`, three
// floats each, into `out_corners` (which may be null to count them). Returns how many. A corner it is
// within a centimeter of, seen from above, is passed, as the crowd passes it and stops at the end
// (DetourPathCorridor.cpp, dtPathCorridor::findCorners, MIN_TARGET_DIST): so where the crowd stops at
// its end none of the way is left, on a slope too, where that centimeter is more along the ground.
ABYSS_RECAST_API int32_t abyss_recast_agent_path(void* navmesh, int32_t agent, float* out_corners, int32_t max_corners)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || held->Crowd == nullptr)
    {
        return 0;
    }

    const dtCrowdAgent* walking = held->Crowd->getAgent(agent);
    if (walking == nullptr || !walking->active || walking->state != DT_CROWDAGENT_STATE_WALKING
        || walking->targetState != DT_CROWDAGENT_TARGET_VALID || walking->corridor.getPathCount() == 0)
    {
        return 0;
    }

    float corners[MaxAgentCorners * 3];
    unsigned char flags[MaxAgentCorners];
    int count = 0;
    held->Query->findStraightPath(walking->npos, walking->corridor.getTarget(), walking->corridor.getPath(), walking->corridor.getPathCount(), corners, flags, nullptr, &count, MaxAgentCorners);
    int passed = 0;
    while (passed < count && (flags[passed] & DT_STRAIGHTPATH_OFFMESH_CONNECTION) == 0 && dtVdist2DSqr(&corners[passed * 3], walking->npos) <= dtSqr(PassedCorner))
    {
        ++passed;
    }

    count -= passed;
    if (out_corners != nullptr)
    {
        std::memcpy(out_corners, &corners[passed * 3], sizeof(float) * 3 * static_cast<size_t>(dtMin(count, max_corners)));
    }

    return count;
}

// What agent `agent` is doing, into `*out_state`. Returns 1, or 0 where it is no agent.
ABYSS_RECAST_API int32_t abyss_recast_agent_state(void* navmesh, int32_t agent, AbyssRecastAgentState* out_state)
{
    auto* held = static_cast<NavMesh*>(navmesh);
    if (held == nullptr || held->Crowd == nullptr || out_state == nullptr)
    {
        return 0;
    }

    const dtCrowdAgent* walking = held->Crowd->getAgent(agent);
    if (walking == nullptr || !walking->active)
    {
        return 0;
    }

    AbyssRecastAgentState& state = *out_state;
    dtVcopy(state.Position, walking->npos);
    dtVcopy(state.Velocity, walking->vel);
    dtVcopy(state.NextCorner, walking->ncorners > 0 ? &walking->cornerVerts[0] : walking->npos);
    state.OnNavMesh = walking->state == DT_CROWDAGENT_STATE_WALKING ? 1 : 0;
    state.Moving = walking->targetState != DT_CROWDAGENT_TARGET_NONE && walking->targetState != DT_CROWDAGENT_TARGET_FAILED ? 1 : 0;
    state.PathPending = walking->targetState == DT_CROWDAGENT_TARGET_REQUESTING
        || walking->targetState == DT_CROWDAGENT_TARGET_WAITING_FOR_QUEUE
        || walking->targetState == DT_CROWDAGENT_TARGET_WAITING_FOR_PATH ? 1 : 0;
    state.Partial = walking->partial ? 1 : 0;
    const Crossing& crossing = held->Crossings[static_cast<size_t>(agent)];
    const bool crossing_now = walking->state == DT_CROWDAGENT_STATE_OFFMESH && crossing.Link >= 0;
    state.Link = crossing_now ? crossing.Link : -1;
    dtVcopy(state.LinkStart, crossing_now ? crossing.Start : walking->npos);
    dtVcopy(state.LinkEnd, crossing_now ? crossing.End : walking->npos);
    state.RemainingDistance = 0.0f;

    float corners[MaxAgentCorners * 3];
    const int count = abyss_recast_agent_path(navmesh, agent, corners, MaxAgentCorners);
    const float* from = walking->npos;
    for (int i = 0; i < count; ++i)
    {
        state.RemainingDistance += dtVdist(from, &corners[i * 3]);
        from = &corners[i * 3];
    }

    return 1;
}
