namespace RescueCity.Contracts
{
    /// <summary>Well-known PrefabCatalog slots. Add new keys here (integrator-owned) rather than inventing strings.</summary>
    public static class CatalogKeys
    {
        public const string BuildingTower = "building/tower";
        public const string BuildingOffice = "building/office";
        public const string BuildingShop = "building/shop";
        public const string BuildingHouse = "building/house";
        public const string BuildingWarehouse = "building/warehouse";
        public const string BuildingPolice = "building/police";
        public const string BuildingFire = "building/fire";
        public const string BuildingHospital = "building/hospital";

        public const string VehicleSedan = "vehicle/sedan";
        public const string VehicleHatch = "vehicle/hatch";
        public const string VehicleVan = "vehicle/van";
        public const string VehiclePickup = "vehicle/pickup";
        public const string VehicleBus = "vehicle/bus";
        public const string VehiclePolice = "vehicle/police";
        public const string VehicleFireTruck = "vehicle/firetruck";
        public const string VehicleAmbulance = "vehicle/ambulance";

        public const string CharacterAdult = "character/adult";
        public const string CharacterChild = "character/child";
        public const string CharacterPolice = "character/police";
        public const string CharacterFirefighter = "character/firefighter";
        public const string CharacterParamedic = "character/paramedic";
        public const string AnimalCat = "animal/cat";
        public const string AnimalDog = "animal/dog";
        public const string AnimalBird = "animal/bird";

        public const string PropTree = "prop/tree";
        public const string PropLamp = "prop/lamp";
        public const string PropHydrant = "prop/hydrant";
        public const string PropBench = "prop/bench";
        public const string PropBush = "prop/bush";
        public const string PropContainer = "prop/container";
        public const string PropBin = "prop/bin";
        public const string PropPlanter = "prop/planter";
        public const string PropFountain = "prop/fountain";
        public const string PropPlayground = "prop/playground";
        public const string PropCrane = "prop/crane";
        public const string PropTrafficLight = "prop/trafficlight";
        public const string PropBusStop = "prop/busstop";

        public static readonly string[] All =
        {
            BuildingTower, BuildingOffice, BuildingShop, BuildingHouse, BuildingWarehouse, BuildingPolice, BuildingFire, BuildingHospital,
            VehicleSedan, VehicleHatch, VehicleVan, VehiclePickup, VehicleBus, VehiclePolice, VehicleFireTruck, VehicleAmbulance,
            CharacterAdult, CharacterChild, CharacterPolice, CharacterFirefighter, CharacterParamedic, AnimalCat, AnimalDog, AnimalBird,
            PropTree, PropLamp, PropHydrant, PropBench, PropBush, PropContainer, PropBin, PropPlanter, PropFountain, PropPlayground,
            PropCrane, PropTrafficLight, PropBusStop,
        };
    }
}
