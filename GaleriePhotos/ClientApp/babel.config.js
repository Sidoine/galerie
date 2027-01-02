module.exports = function (api) {
  api.cache(true);

  return {
    presets: [["expo/internal/babel-preset", { worklets: false }]],
    plugins: [["react-native-worklets/plugin", { disableSourceMaps: true }]],
  };
};
