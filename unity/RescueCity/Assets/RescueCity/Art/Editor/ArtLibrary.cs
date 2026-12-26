using System.Collections.Generic;
using RescueCity.Contracts;

namespace RescueCity.Art.EditorTools
{
    public enum ArtKind { Building, Vehicle, Prop, Tree, Bush, Character, Animal }

    /// <summary>One third-party model wrapped into one catalog prefab variant.</summary>
    public sealed class ArtItem
    {
        public string Key;       // CatalogKeys.*
        public string Source;    // asset path under Assets/ThirdParty
        public ArtKind Kind;
        public string Name;      // prefab name
        public int MaxTexture = 1024;
        public bool Emergency;   // vehicles: siren markers
        public bool FireTruck;   // vehicles: ladder/hose markers
        public float TargetLength; // animals: rescale so the longest horizontal side has this length (m)
        public float TargetHeight; // animals: rescale to this height (m), used when TargetLength is 0

        public ArtItem(string key, string source, ArtKind kind, string name, int maxTexture = 1024)
        {
            Key = key; Source = source; Kind = kind; Name = name; MaxTexture = maxTexture;
        }
    }

    /// <summary>Which third-party asset fills which catalog slot (see unity/ART_SHORTLIST.md for the reasoning).</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ArtLibrary
    {
        public const string ThirdParty = "Assets/ThirdParty/";
        public const string Out = "Assets/RescueCity/Art/";
        const string G = ThirdParty + "Grab3D/";

        static ArtItem B(string key, string kit, string slug, string name) => new ArtItem(key, $"{G}{kit}/{slug}.glb", ArtKind.Building, name, 2048);
        static ArtItem V(string key, string kit, string slug, string name, bool emergency = false, bool fire = false) =>
            new ArtItem(key, $"{G}{kit}/{slug}.glb", ArtKind.Vehicle, name, emergency ? 2048 : 1024) { Emergency = emergency, FireTruck = fire };
        static ArtItem P(string key, string kit, string slug, string name, ArtKind kind = ArtKind.Prop) => new ArtItem(key, $"{G}{kit}/{slug}.glb", kind, name);
        static ArtItem C(string key, string slug, string name) => new ArtItem(key, $"{G}CozyVillagersKit/{slug}.glb", ArtKind.Character, name);

        public static readonly List<ArtItem> Items = new List<ArtItem>
        {
            B(CatalogKeys.BuildingTower, "CozyBuildingsKit", "skyscraper", "Tower_Skyscraper"),
            B(CatalogKeys.BuildingTower, "CozyDowntownCityKit", "art-deco-skyscraper", "Tower_ArtDeco"),
            B(CatalogKeys.BuildingTower, "CozyDowntownCityKit", "office-tower", "Tower_Office"),
            B(CatalogKeys.BuildingTower, "CozyDowntownCityKit", "high-rise-apartment", "Tower_HighRiseApartment"),
            B(CatalogKeys.BuildingOffice, "CozyBuildingsKit", "office-building", "Office_Building"),
            B(CatalogKeys.BuildingOffice, "CozyDowntownCityKit", "hotel", "Office_Hotel"),
            B(CatalogKeys.BuildingOffice, "CozyDowntownCityKit", "department-store", "Office_DepartmentStore"),
            B(CatalogKeys.BuildingOffice, "CozyDowntownCityKit", "mixed-use-building", "Office_MixedUse"),
            B(CatalogKeys.BuildingShop, "CozyDowntownCityKit", "corner-shop", "Shop_Corner"),
            B(CatalogKeys.BuildingShop, "CozyDowntownCityKit", "convenience-store", "Shop_Convenience"),
            B(CatalogKeys.BuildingShop, "CozyDowntownCityKit", "pharmacy", "Shop_Pharmacy"),
            B(CatalogKeys.BuildingShop, "CozyCafeBakeryKit", "cafe-building", "Shop_Cafe"),
            B(CatalogKeys.BuildingHouse, "CozyBuildingsKit", "suburban-family-house", "House_SuburbanFamily"),
            B(CatalogKeys.BuildingHouse, "CozyHomesAroundTheWorldKit", "modern-house", "House_Modern"),
            B(CatalogKeys.BuildingHouse, "CozyHomesAroundTheWorldKit", "bungalow", "House_Bungalow"),
            B(CatalogKeys.BuildingHouse, "CozyBuildingsKit", "cottage-house", "House_Cottage"),
            B(CatalogKeys.BuildingHouse, "CozyHomesAroundTheWorldKit", "colonial-house", "House_Colonial"),
            B(CatalogKeys.BuildingWarehouse, "CozyBuildingsKit", "warehouse", "Warehouse_Hall"),
            B(CatalogKeys.BuildingWarehouse, "CozyBuildingsKit", "factory", "Warehouse_Factory"),
            B(CatalogKeys.BuildingPolice, "CozyPoliceEmergencyKit", "police-station-building", "Station_Police"),
            B(CatalogKeys.BuildingPolice, "CozyBuildingsKit", "police-station", "Station_Police_Classic"),
            B(CatalogKeys.BuildingFire, "CozyPoliceEmergencyKit", "fire-station-building", "Station_Fire"),
            B(CatalogKeys.BuildingFire, "CozyBuildingsKit", "fire-station", "Station_Fire_Classic"),
            B(CatalogKeys.BuildingHospital, "CozyBuildingsKit", "hospital", "Station_Hospital"),

            V(CatalogKeys.VehicleSedan, "CozyVehiclesKit", "sedan", "Car_Sedan"),
            V(CatalogKeys.VehicleSedan, "CozyVehiclesKit", "taxi", "Car_Taxi"),
            V(CatalogKeys.VehicleSedan, "CozyCarsKit", "electric-car", "Car_Electric"),
            V(CatalogKeys.VehicleHatch, "CozyVehiclesKit", "hatchback", "Car_Hatchback"),
            V(CatalogKeys.VehicleHatch, "CozyCarsKit", "compact-car", "Car_Compact"),
            V(CatalogKeys.VehicleVan, "CozyVehiclesKit", "delivery-van", "Van_Delivery"),
            V(CatalogKeys.VehicleVan, "CozyCarsKit", "minivan", "Van_Minivan"),
            V(CatalogKeys.VehiclePickup, "CozyVehiclesKit", "pickup-truck", "Pickup_Truck"),
            V(CatalogKeys.VehiclePickup, "CozyVehiclesKit", "suv", "Pickup_SUV"),
            V(CatalogKeys.VehicleBus, "CozyVehiclesKit", "city-bus", "Bus_City"),
            V(CatalogKeys.VehiclePolice, "CozyPoliceEmergencyKit", "police-car-cozy", "Police_Car", emergency: true),
            V(CatalogKeys.VehiclePolice, "CozyVehiclesKit", "police-car", "Police_Car_Classic", emergency: true),
            V(CatalogKeys.VehicleFireTruck, "CozyPoliceEmergencyKit", "fire-truck-cozy", "Fire_Truck", emergency: true, fire: true),
            V(CatalogKeys.VehicleFireTruck, "CozyVehiclesKit", "fire-truck", "Fire_Truck_Classic", emergency: true, fire: true),
            V(CatalogKeys.VehicleAmbulance, "CozyVehiclesKit", "ambulance", "Ambulance", emergency: true),
            V(CatalogKeys.VehicleAmbulance, "CozyPoliceEmergencyKit", "rescue-van-cozy", "Ambulance_RescueVan", emergency: true),

            C(CatalogKeys.CharacterAdult, "cozy-villager-shopkeeper", "Adult_Shopkeeper"),
            C(CatalogKeys.CharacterAdult, "cozy-villager-teacher", "Adult_Teacher"),
            C(CatalogKeys.CharacterAdult, "cozy-villager-gardener", "Adult_Gardener"),
            C(CatalogKeys.CharacterAdult, "cozy-villager-hiker", "Adult_Hiker"),
            C(CatalogKeys.CharacterAdult, "cozy-villager-grandma", "Adult_Grandma"),
            C(CatalogKeys.CharacterAdult, "cozy-villager-grandpa", "Adult_Grandpa"),
            C(CatalogKeys.CharacterAdult, "cozy-villager-mail-carrier", "Adult_MailCarrier"),
            C(CatalogKeys.CharacterAdult, "cozy-villager-baker", "Adult_Baker"),
            C(CatalogKeys.CharacterChild, "cozy-villager-kid", "Child_Kid"),
            C(CatalogKeys.CharacterChild, "cozy-villager-teen", "Child_Teen"),
            C(CatalogKeys.CharacterPolice, "cozy-villager-police-officer", "Police_Officer"),
            C(CatalogKeys.CharacterFirefighter, "cozy-villager-firefighter", "Firefighter"),
            C(CatalogKeys.CharacterParamedic, "cozy-villager-doctor", "Paramedic"),

            new ArtItem(CatalogKeys.AnimalCat, ThirdParty + "Vuena/LowPolyAnimals/animal_cat.fbx", ArtKind.Animal, "Cat") { TargetLength = 0.55f },
            new ArtItem(CatalogKeys.AnimalDog, ThirdParty + "Quaternius/UltimateAnimatedAnimals/ShibaInu.glb", ArtKind.Animal, "Dog_Shiba") { TargetLength = 0.85f },
            new ArtItem(CatalogKeys.AnimalBird, ThirdParty + "Vuena/LowPolyAnimals/animal_owl.fbx", ArtKind.Animal, "Bird_Owl") { TargetHeight = 0.32f },

            P(CatalogKeys.PropTree, "CozyNatureKit", "oak-tree", "Tree_Oak", ArtKind.Tree),
            P(CatalogKeys.PropTree, "CozyNatureKit", "maple-tree", "Tree_Maple", ArtKind.Tree),
            P(CatalogKeys.PropTree, "CozyNatureKit", "birch-tree", "Tree_Birch", ArtKind.Tree),
            P(CatalogKeys.PropBush, "CozyNatureKit", "bush", "Bush_Round", ArtKind.Bush),
            P(CatalogKeys.PropBush, "CozyPlantsKit", "berry-bush", "Bush_Berry", ArtKind.Bush),
            P(CatalogKeys.PropLamp, "UrbanStreetKit", "street-light", "Lamp_Street"),
            P(CatalogKeys.PropHydrant, "UrbanStreetKit", "fire-hydrant", "Hydrant"),
            P(CatalogKeys.PropBench, "UrbanStreetKit", "park-bench", "Bench_Park"),
            P(CatalogKeys.PropContainer, "Misc", "shipping-container-proz", "Container_20ft"),
            P(CatalogKeys.PropBin, "Misc", "trash-can", "Bin_TrashCan"),
            P(CatalogKeys.PropBin, "CozyGasStationRoadsideKit", "roadside-trash-bin", "Bin_Roadside"),
            P(CatalogKeys.PropPlanter, "UrbanStreetKit", "street-planter", "Planter_Street"),
            P(CatalogKeys.PropFountain, "CozyHousesVillageKit", "fountain", "Fountain"),
            P(CatalogKeys.PropPlayground, "CozyPlaygroundGymKit", "play-tower", "Playground_Tower"),
            P(CatalogKeys.PropPlayground, "CozyPlaygroundGymKit", "playground-slide", "Playground_Slide"),
            P(CatalogKeys.PropPlayground, "CozyPlaygroundGymKit", "climbing-frame", "Playground_ClimbingFrame"),
            P(CatalogKeys.PropPlayground, "CozyToysKit", "swing-set", "Playground_SwingSet"),
            P(CatalogKeys.PropCrane, "CozyConstructionKit", "construction-crane", "Crane_Tower"),
            P(CatalogKeys.PropTrafficLight, "UrbanStreetKit", "traffic-light", "TrafficLight"),
            P(CatalogKeys.PropBusStop, "UrbanStreetKit", "bus-stop-shelter", "BusStop_Shelter"),
        };

        /// <summary>Catalog notes per key (shown in the PrefabCatalog inspector).</summary>
        public static readonly Dictionary<string, string> Notes = new Dictionary<string, string>
        {
            [CatalogKeys.BuildingTower] = "Grab3D Cozy kits (CC0). Real size, pivot ground-centre, entrance faces +Z. Native footprints 24-39 m, 51-117 m tall: scale X/Z/Y to the CityGen AABB (non-uniform is fine). BoxCollider on Building layer.",
            [CatalogKeys.BuildingOffice] = "Grab3D (CC0). 24-36 m wide, 17-30 m tall. Scale to the lot. BoxCollider on Building layer.",
            [CatalogKeys.BuildingShop] = "Grab3D (CC0). ~12-13 m lots, 5.7-16 m tall. Scale to the lot. BoxCollider on Building layer.",
            [CatalogKeys.BuildingHouse] = "Grab3D (CC0). 9-15 m wide, 6-10 m tall incl. roof. Front door faces +Z. BoxCollider on Building layer.",
            [CatalogKeys.BuildingWarehouse] = "Grab3D (CC0). 44x39x9.5 m hall, 49x27.5x24 m factory. Scale to the lot.",
            [CatalogKeys.BuildingPolice] = "Grab3D Police & Emergency kit (CC0). 12x12x11 m (variant 0), 15x14x14 m (variant 1); CityGen station lots are 74x42 m - scale up or place on part of the lot.",
            [CatalogKeys.BuildingFire] = "Grab3D (CC0). 24x12x14 m with 3 engine bays (variant 0), 20x18x18 m (variant 1).",
            [CatalogKeys.BuildingHospital] = "Grab3D (CC0). 27x24x20 m, helipad on roof, neutral 'H' signs (no red cross).",
            [CatalogKeys.VehicleSedan] = "Grab3D Cozy Vehicles (CC0). Visual only: Body, Wheel_FL/FR/RL/RR (pivot on axle, roll around local X), Headlights, BrakeLights markers. Forward +Z, pivot ground-centre.",
            [CatalogKeys.VehicleHatch] = "Grab3D (CC0). Same rig names as sedan.",
            [CatalogKeys.VehicleVan] = "Grab3D (CC0). Same rig names as sedan.",
            [CatalogKeys.VehiclePickup] = "Grab3D (CC0). Same rig names as sedan.",
            [CatalogKeys.VehicleBus] = "Grab3D (CC0). 12.4 m city bus. Same rig names as sedan.",
            [CatalogKeys.VehiclePolice] = "Grab3D (CC0). Adds Siren_Red/Siren_Blue markers on the light bar.",
            [CatalogKeys.VehicleFireTruck] = "Grab3D (CC0). LadderPivot holds the ladder (rotate around local X to raise), HoseMount at the rear, Siren_Red/Siren_Blue on the light bar.",
            [CatalogKeys.VehicleAmbulance] = "Grab3D (CC0). Siren_Red/Siren_Blue markers.",
            [CatalogKeys.CharacterAdult] = "Grab3D Cozy Villagers (CC0), auto-rigged as Humanoid by ArtLibraryBuilder; Animator 'Character' (Speed m/s, Grounded, Jump, InVehicle, Spray, Wave) with Quaternius UAL clips (CC0).",
            [CatalogKeys.CharacterChild] = "Grab3D Cozy Villagers kid/teen (CC0), Humanoid, same Animator as adults.",
            [CatalogKeys.CharacterPolice] = "Grab3D cozy police officer (CC0), Humanoid, same Animator.",
            [CatalogKeys.CharacterFirefighter] = "Grab3D cozy firefighter (CC0), Humanoid, same Animator.",
            [CatalogKeys.CharacterParamedic] = "Grab3D cozy doctor (white coat, CC0) used as paramedic, Humanoid, same Animator.",
            [CatalogKeys.AnimalCat] = "Vuena free low-poly animals (CC0). Generic rig; Animator 'Animal_Cat' (Speed, Grounded, Jump) on the Model child.",
            [CatalogKeys.AnimalDog] = "Quaternius Shiba Inu (CC0, via poly.pizza). Generic rig; Animator 'Animal_Dog' (Speed, Grounded, Jump) on the Model child.",
            [CatalogKeys.AnimalBird] = "Vuena owl (CC0) - no CC0 pigeon/sparrow found. Generic rig; Animator 'Animal_Bird' (Speed: 0 idle, >0 fly).",
            [CatalogKeys.PropTree] = "Grab3D Cozy Nature (CC0). 6-8 m wide stylised trees, trunk CapsuleCollider on Prop layer.",
            [CatalogKeys.PropLamp] = "Grab3D Urban Street (CC0). 8 m street light, arm points +Z; LED panel child 'street-light_led_panel' is emissive.",
            [CatalogKeys.PropHydrant] = "Grab3D Urban Street (CC0). 0.74 m.",
            [CatalogKeys.PropBench] = "Grab3D Urban Street (CC0). 1.8 m, seat faces +Z.",
            [CatalogKeys.PropBush] = "Grab3D (CC0). ~1 m bushes.",
            [CatalogKeys.PropContainer] = "Grab3D (CC0). 20 ft ISO container (6.1 m long along Z). CityGen uses 12.2 m (40 ft) footprints: scale Z by 2 or place two.",
            [CatalogKeys.PropBin] = "Grab3D (CC0). ~1 m bins.",
            [CatalogKeys.PropPlanter] = "Grab3D Urban Street (CC0). 1.2 m square planter.",
            [CatalogKeys.PropFountain] = "Grab3D (CC0). 3.4 m village fountain; 'fountain_water' child can be swapped for an animated water material.",
            [CatalogKeys.PropPlayground] = "Grab3D Playground kit (CC0). Play tower, slide, climbing frame, swing set (swings are separate children).",
            [CatalogKeys.PropCrane] = "Grab3D (CC0). Game-scale tower crane, 14 m high; catalog scale 2.5 brings it near CityGen's 40 m mast. 'construction-crane_upper' rotates around local Y.",
            [CatalogKeys.PropTrafficLight] = "Grab3D Urban Street (CC0). 3.5 m pole; lens children traffic-light_lens_red/yellow/green have their own emissive materials. Signal faces +Z.",
            [CatalogKeys.PropBusStop] = "Grab3D Urban Street (CC0). 3.1 m shelter, open side faces +Z.",
        };

        /// <summary>Uniform catalog scale per key (prefabs are real-world metres; only game-scale fixes here).</summary>
        public static readonly Dictionary<string, float> Scale = new Dictionary<string, float>
        {
            [CatalogKeys.PropCrane] = 2.5f,
        };
    }
}

